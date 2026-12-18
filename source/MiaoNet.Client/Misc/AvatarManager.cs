using System.Net.Http.Headers;
using MiaoNet.ClientShared;

namespace Celeste.Mod.MiaoNet;

public static class AvatarManager
{
    private static readonly AvatarCacheManager manager;

    static AvatarManager()
    {
        string? pathCache = Everest.Loader.PathCache ?? throw new InvalidOperationException(
            "AvatarManager was used before Everest finished initializing."
        );

        string userAgent = $"MiaoNet.Client/{MiaoNetModule.Instance.Metadata.VersionString}";
        HttpClient httpClient = new();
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
                }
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
}
