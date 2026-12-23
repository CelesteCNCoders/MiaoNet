using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;

namespace Celeste.Mod.MiaoNet;

internal sealed class CompanionServer : IDisposable
{
    private const int FirstPort = 21474;
    private const string Protocol = "miaonet.v1";
    private const string IconPrefix = "/icon/";
    private const string AvatarPrefix = "/avatar/";

    private readonly Action<CompanionPeer> connected;
    private readonly Action<CompanionPeer, string> received;
    private readonly Action<CompanionPeer> disconnected;
    private readonly Func<string, string?> avatarPath;
    private readonly Func<string, byte[]?> iconData;
    private readonly Action<Exception> logError;
    private readonly HttpListener listener;
    private readonly string authority;
    private readonly string token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    private readonly CancellationTokenSource shutdown = new();
    private readonly CancellationToken stopping;
    private int disposed;

    public string OpenUrl => $"http://{authority}/#{token}";

    public CompanionServer(
        Action<CompanionPeer> connected,
        Action<CompanionPeer, string> received,
        Action<CompanionPeer> disconnected,
        Func<string, string?> avatarPath,
        Func<string, byte[]?> iconData,
        Action<Exception> logError
    )
    {
        this.connected = connected;
        this.received = received;
        this.disconnected = disconnected;
        this.avatarPath = avatarPath;
        this.iconData = iconData;
        this.logError = logError;
        (listener, authority) = StartListener();
        stopping = shutdown.Token;
        stopping.Register(listener.Close);
        _ = Task.Run(AcceptAsync);
    }

    private static (HttpListener, string) StartListener()
    {
        for (int attempt = 1; ; attempt++)
        {
            int port = attempt == 1 ? FirstPort : RandomNumberGenerator.GetInt32(49152, 65536);
            string authority = $"127.0.0.1:{port}";
            HttpListener listener = new();
            listener.Prefixes.Add($"http://{authority}/");
            try
            {
                listener.Start();
                return (listener, authority);
            }
            catch (Exception e) when (e is HttpListenerException or SocketException)
            {
                listener.Close();
                if (attempt == 32)
                    throw;
            }
        }
    }

    private async Task AcceptAsync()
    {
        try
        {
            while (!stopping.IsCancellationRequested)
            {
                HttpListenerContext context = await listener.GetContextAsync();
                _ = HandleAsync(context);
            }
        }
        catch (Exception) when (stopping.IsCancellationRequested) { }
        catch (Exception e)
        {
            ReportError("accept", e);
            Dispose();
        }
    }

    private async Task HandleAsync(HttpListenerContext context)
    {
        try
        {
            HttpListenerRequest request = context.Request;
            using HttpListenerResponse response = context.Response;
            stopping.ThrowIfCancellationRequested();
            response.Headers["Cache-Control"] = "no-store";
            response.Headers["X-Content-Type-Options"] = "nosniff";
            response.Headers["Cross-Origin-Resource-Policy"] = "same-origin";
            response.Headers["Content-Security-Policy"] =
                "default-src 'none'; base-uri 'none'; frame-ancestors 'none'; form-action 'none'; " +
                "script-src 'self'; style-src 'self'; style-src-attr 'unsafe-inline'; img-src 'self' blob:; " +
                $"connect-src 'self' ws://{authority}";

            if (request.Headers["Host"] != authority || !IPAddress.IsLoopback(request.RemoteEndPoint.Address)
                || !IPAddress.IsLoopback(request.LocalEndPoint.Address))
            {
                response.StatusCode = (int)HttpStatusCode.Forbidden;
                return;
            }
            if (request.HttpMethod != "GET")
            {
                response.StatusCode = (int)HttpStatusCode.MethodNotAllowed;
                response.Headers["Allow"] = "GET";
                return;
            }

            string? path = request.RawUrl;
            if (path == "/ws")
            {
                await AcceptPeerAsync(context);
                return;
            }

            response.StatusCode = (int)HttpStatusCode.NotFound;
            using Stream? content = path switch
            {
                "/" => OpenAsset(response, "Companion.index.html", "text/html"),
                "/app.js" => OpenAsset(response, "Companion.app.js", "text/javascript"),
                "/app.css" => OpenAsset(response, "Companion.app.css", "text/css"),
                not null when path.StartsWith(AvatarPrefix, StringComparison.Ordinal)
                    => OpenImage(context, path[AvatarPrefix.Length..], icon: false),
                not null when path.StartsWith(IconPrefix, StringComparison.Ordinal)
                    => OpenImage(context, path[IconPrefix.Length..], icon: true),
                _ => null
            };
            if (content is null)
                return;

            response.StatusCode = (int)HttpStatusCode.OK;
            response.ContentLength64 = content.Length;
            await content.CopyToAsync(response.OutputStream, stopping);
        }
        catch (Exception e) when (stopping.IsCancellationRequested || e is WebSocketException or HttpListenerException or OperationCanceledException) { }
        catch (Exception e)
        {
            ReportError("request", e);
        }
    }

    private static Stream? OpenAsset(HttpListenerResponse response, string name, string contentType)
    {
        response.ContentType = contentType + "; charset=utf-8";
        return typeof(CompanionServer).Assembly.GetManifestResourceStream(name);
    }

    private Stream? OpenImage(HttpListenerContext context, string key, bool icon)
    {
        HttpListenerRequest request = context.Request;
        HttpListenerResponse response = context.Response;
        string? origin = request.Headers["Origin"];
        // Same-origin GET requests can omit Origin.
        if ((origin is not null && origin != $"http://{authority}")
            || request.Headers["Sec-Fetch-Site"] is not (null or "same-origin"))
        {
            response.StatusCode = (int)HttpStatusCode.Forbidden;
            return null;
        }
        if (!HasToken(request.Headers["Authorization"], "Bearer "))
        {
            response.StatusCode = (int)HttpStatusCode.Unauthorized;
            response.Headers["WWW-Authenticate"] = "Bearer";
            return null;
        }
        if (key.Length == 0 || key.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-'))
            return null;

        response.ContentType = "image/png";
        if (icon)
        {
            byte[]? data = iconData(key);
            return data is null ? null : new MemoryStream(data, writable: false);
        }

        string? path = avatarPath(key);
        if (path is null)
            return null;
        try
        {
            return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 4096, true);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }

    private bool HasToken(string? value, string prefix)
    {
        return value is not null && value.StartsWith(prefix, StringComparison.Ordinal)
            && CryptographicOperations.FixedTimeEquals(
                MemoryMarshal.AsBytes(value.AsSpan(prefix.Length)), MemoryMarshal.AsBytes(token.AsSpan())
            );
    }

    private async Task AcceptPeerAsync(HttpListenerContext context)
    {
        HttpListenerRequest request = context.Request;
        if (!request.IsWebSocketRequest)
        {
            context.Response.StatusCode = (int)HttpStatusCode.BadRequest;
            return;
        }
        string[]? protocols = request.Headers["Sec-WebSocket-Protocol"]?.Split(',', StringSplitOptions.TrimEntries);
        if (request.Headers["Origin"] != $"http://{authority}"
            || protocols is not [Protocol, string credential] || !HasToken(credential, "token."))
        {
            context.Response.StatusCode = (int)HttpStatusCode.Forbidden;
            return;
        }

        using WebSocket socket = (await context.AcceptWebSocketAsync(Protocol)).WebSocket;
        stopping.ThrowIfCancellationRequested();
        CompanionPeer peer = new();
        try
        {
            connected(peer);
            await peer.RunAsync(socket, received, stopping);
        }
        finally
        {
            peer.Close();
            disconnected(peer);
        }
    }

    private void ReportError(string operation, Exception error)
    {
        // Exception messages can contain request headers or serialized user data.
        try
        {
            logError(new InvalidOperationException($"Companion {operation} failed ({error.GetType().Name}, 0x{error.HResult:X8})."));
        }
        catch (Exception) { }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0)
            return;

        try
        {
            shutdown.Cancel();
        }
        catch (AggregateException e)
        {
            ReportError("shutdown", e);
        }
        finally
        {
            shutdown.Dispose();
        }
    }
}

internal sealed class CompanionPeer
{
    private const int MaxMessageBytes = 4 * 1024;
    private const int MaxMessagesPerSecond = 32;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly Channel<object> outgoing = Channel.CreateBounded<object>(64);
    private readonly TaskCompletionSource closed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public bool IsClosed => closed.Task.IsCompleted;

    public void Send(object message)
    {
        // Disconnect a slow reader rather than silently losing a state update.
        if (!IsClosed && !outgoing.Writer.TryWrite(message))
            Close();
    }

    internal void Close()
    {
        closed.TrySetResult();
        outgoing.Writer.TryComplete();
    }

    internal async Task RunAsync(WebSocket socket, Action<CompanionPeer, string> received, CancellationToken stopping)
    {
        using CancellationTokenSource lifetime = CancellationTokenSource.CreateLinkedTokenSource(stopping);
        using CancellationTokenRegistration abort = lifetime.Token.Register(() =>
        {
            Close();
            socket.Abort();
        });
        Task sending = SendAsync(socket, lifetime.Token);
        Task<WebSocketCloseStatus> receiving = ReceiveAsync(socket, received, lifetime.Token);
        Task first = await Task.WhenAny(sending, receiving, closed.Task);
        Close();

        if (first != receiving || !receiving.IsCompletedSuccessfully)
        {
            lifetime.Cancel();
            await Task.WhenAll(sending, receiving);
            return;
        }

        // The close frame cannot overlap an in-flight send.
        lifetime.CancelAfter(TimeSpan.FromSeconds(1));
        await sending;
        await socket.CloseOutputAsync(await receiving, null, lifetime.Token);
    }

    private async Task SendAsync(WebSocket socket, CancellationToken cancellationToken)
    {
        await foreach (object message in outgoing.Reader.ReadAllAsync(cancellationToken))
        {
            if (IsClosed)
                break;
            byte[] data = JsonSerializer.SerializeToUtf8Bytes(message, message.GetType(), JsonOptions);
            await socket.SendAsync(data.AsMemory(), WebSocketMessageType.Text, true, cancellationToken);
        }
    }

    private async Task<WebSocketCloseStatus> ReceiveAsync(
        WebSocket socket,
        Action<CompanionPeer, string> received,
        CancellationToken cancellationToken
    )
    {
        // One extra byte distinguishes overflow from an empty final fragment at the limit.
        byte[] buffer = new byte[MaxMessageBytes + 1];
        Stopwatch window = Stopwatch.StartNew();
        int messages = 0;
        int length = 0;
        while (true)
        {
            ValueWebSocketReceiveResult result = await socket.ReceiveAsync(buffer.AsMemory(length), cancellationToken);
            if (result.MessageType == WebSocketMessageType.Close)
                return WebSocketCloseStatus.NormalClosure;
            if (result.MessageType != WebSocketMessageType.Text)
                return WebSocketCloseStatus.InvalidMessageType;
            length += result.Count;
            if (length > MaxMessageBytes)
                return WebSocketCloseStatus.MessageTooBig;
            if (!result.EndOfMessage)
                continue;

            if (window.Elapsed >= TimeSpan.FromSeconds(1))
            {
                window.Restart();
                messages = 0;
            }
            if (++messages > MaxMessagesPerSecond)
                return WebSocketCloseStatus.PolicyViolation;
            if (IsClosed)
                return WebSocketCloseStatus.EndpointUnavailable;

            received(this, Encoding.UTF8.GetString(buffer, 0, length));
            length = 0;
        }
    }
}
