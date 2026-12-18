using System.Net;
using System.Net.Sockets;
using MiaoNet.ClientShared;

namespace Celeste.Mod.MiaoNet;

public static class AvatarManager
{
    private static readonly AvatarCacheManager manager;

    static AvatarManager()
    {
        string? pathCache = Everest.Loader.PathCache ?? throw new InvalidOperationException(
            SR.AvatarManagerUsedBeforeEverestInitialization
        );

        string userAgent = $"MiaoNet.Client/{MiaoNetModule.Instance.Metadata.VersionString}";
        SocketsHttpHandler handler = new()
        {
            AllowAutoRedirect = false,
            UseProxy = false,
            ConnectTimeout = TimeSpan.FromSeconds(10),
            ConnectCallback = ConnectPublicHostAsync
        };
        HttpClient httpClient = new(handler) { Timeout = TimeSpan.FromSeconds(20) };
        httpClient.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", userAgent);
        Logger.Info(LT.MiaoNetAvatar, $"Using User-Agent {userAgent}.");

        manager = new(
            Path.Combine(pathCache, "MiaoNet", "AvatarCache"),
            httpClient,
            new AvatarCacheManagerCallbacks
            {
                Retry = LogRetry,
                Event = LogEvent,
                MigrationError = e =>
                {
                    Logger.Error(LT.MiaoNetAvatar, "Failed to migrate a cached avatar.");
                    Logger.LogDetailed(e);
                },
                CacheReadError = e =>
                {
                    Logger.Warn(LT.MiaoNetAvatar, "Failed to read avatar cache metadata.");
                    Logger.LogDetailed(e);
                },
                ResolveHostAsync = (host, cancellationToken) => Dns.GetHostAddressesAsync(host, cancellationToken)
            }
        );
    }

    public static Task<string> GetAsync(Uri uri)
        => manager.GetAsync(uri);

    private static void LogRetry(int attempt, TimeSpan delay)
        => Logger.Warn(LT.MiaoNetAvatar, $"Avatar request failed temporarily; retrying in {delay} (attempt {attempt}/3).");

    private static void LogEvent(AvatarCacheManagerEvent cacheEvent)
    {
        switch (cacheEvent.Kind)
        {
            case AvatarCacheManagerEventKind.CacheHit:
                Logger.Debug(LT.MiaoNetAvatar, $"Using locally cached {cacheEvent.Uri}.");
                break;
            case AvatarCacheManagerEventKind.RequestStarted:
                Logger.Debug(LT.MiaoNetAvatar, $"No cache found, requesting {cacheEvent.Uri}...");
                break;
            case AvatarCacheManagerEventKind.Revalidating:
                Logger.Debug(LT.MiaoNetAvatar, $"Revalidating cached {cacheEvent.Uri}...");
                break;
            case AvatarCacheManagerEventKind.NotModified:
                Logger.Debug(LT.MiaoNetAvatar, $"Remote resource is not modified, using cached {cacheEvent.Uri}.");
                break;
            case AvatarCacheManagerEventKind.Updated:
                Logger.Debug(LT.MiaoNetAvatar, $"Remote resource is modified, updating cached {cacheEvent.Uri}.");
                break;
            case AvatarCacheManagerEventKind.MigrationStarted:
                Logger.Info(LT.MiaoNetAvatar, "Migrating v1 avatar cache to v2...");
                break;
            case AvatarCacheManagerEventKind.MigrationCompleted:
                Logger.Info(LT.MiaoNetAvatar, "Migrated v1 avatar cache to v2.");
                break;
        }
    }

    private static async ValueTask<Stream> ConnectPublicHostAsync(
        SocketsHttpConnectionContext context,
        CancellationToken cancellationToken
    )
    {
        IPAddress[] addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, cancellationToken);
        if (addresses.Length == 0 || addresses.Any(address => !AvatarDownloadPolicy.IsPublicAddress(address)))
            throw new IOException(SR.CouldNotConnectToAllowedPublicAvatarHost);

        Exception? lastError = null;
        foreach (IPAddress address in addresses)
        {
            Socket socket = new(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
            try
            {
                await socket.ConnectAsync(new IPEndPoint(address, context.DnsEndPoint.Port), cancellationToken);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch (SocketException e)
            {
                socket.Dispose();
                lastError = e;
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }

        throw new IOException(SR.CouldNotConnectToAllowedPublicAvatarHost, lastError);
    }
}
