using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Celeste.Mod.MiaoNet;

namespace MiaoNet.UnitTest;

[TestClass]
public sealed class CompanionServerTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod, Timeout(10000, CooperativeCancellation = true)]
    public async Task ConcurrentServersServeOnlyTheEmbeddedAppOnDistinctLoopbackPorts()
    {
        using CompanionServer first = Start();
        using CompanionServer second = Start();
        Uri url = new(second.OpenUrl);
        Assert.AreEqual("127.0.0.1", url.Host);
        Uri firstUrl = new(first.OpenUrl);
        Assert.AreNotEqual(firstUrl.Port, url.Port);
        Assert.IsFalse(firstUrl.Fragment.Equals(url.Fragment, StringComparison.Ordinal));
        using HttpClient http = new() { BaseAddress = url };
        CancellationToken ct = TestContext.CancellationToken;
        foreach ((string path, string name) in new[]
        {
            ("/", "Companion.index.html"), ("/app.js", "Companion.app.js"), ("/app.css", "Companion.app.css")
        })
        {
            using HttpResponseMessage response = await http.GetAsync(path, ct);
            response.EnsureSuccessStatusCode();
            Assert.IsTrue(response.Headers.CacheControl?.NoStore ?? false);
            string policy = response.Headers.GetValues("Content-Security-Policy").Single();
            Assert.Contains($"ws://{url.Authority}", policy);
            Assert.Contains("frame-ancestors 'none'", policy);
            using Stream? resource = typeof(CompanionServer).Assembly.GetManifestResourceStream(name);
            Assert.IsNotNull(resource);
            using MemoryStream expected = new();
            await resource.CopyToAsync(expected, ct);
            CollectionAssert.AreEqual(expected.ToArray(), await response.Content.ReadAsByteArrayAsync(ct));
        }

        using HttpResponseMessage unknown = await http.GetAsync("/index.html", ct);
        Assert.AreEqual(HttpStatusCode.NotFound, unknown.StatusCode);
        http.DefaultRequestHeaders.Host = $"localhost:{url.Port}";
        using HttpResponseMessage wrongHost = await http.GetAsync("/", ct);
        Assert.IsFalse(wrongHost.IsSuccessStatusCode);
    }

    [TestMethod, Timeout(10000, CooperativeCancellation = true)]
    public async Task AvatarLookupRequiresBearerAndRejectsCrossOriginRequests()
    {
        ConcurrentQueue<string> keys = new();
        using CompanionServer server = Start(avatarPath: key => { keys.Enqueue(key); return null; });
        Uri url = new(server.OpenUrl);
        using HttpClient http = new() { BaseAddress = url };
        CancellationToken ct = TestContext.CancellationToken;
        using HttpResponseMessage anonymous = await http.GetAsync("/avatar/no-token", ct);
        Assert.AreEqual(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "wrong");
        using HttpResponseMessage wrong = await http.GetAsync("/avatar/wrong", ct);
        Assert.AreEqual(HttpStatusCode.Unauthorized, wrong.StatusCode);
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", url.Fragment[1..]);
        http.DefaultRequestHeaders.Add("Origin", "https://example.invalid");
        using HttpResponseMessage foreign = await http.GetAsync("/avatar/foreign", ct);
        Assert.AreEqual(HttpStatusCode.Forbidden, foreign.StatusCode);
        http.DefaultRequestHeaders.Remove("Origin");
        using HttpResponseMessage missing = await http.GetAsync("/avatar/player-1", ct);
        Assert.AreEqual(HttpStatusCode.NotFound, missing.StatusCode);
        CollectionAssert.AreEqual(new[] { "player-1" }, keys.ToArray());
    }

    [TestMethod, Timeout(10000, CooperativeCancellation = true)]
    public async Task IconRequiresAuthenticationAndExpiresWithSession()
    {
        ConcurrentDictionary<string, byte[]> icons = new();
        byte[] png = [137, 80, 78, 71, 13, 10, 26, 10];
        icons["session-1"] = png;
        using CompanionServer server = Start(iconData: icons.GetValueOrDefault);
        Uri url = new(server.OpenUrl);
        using HttpClient http = new() { BaseAddress = url };
        CancellationToken ct = TestContext.CancellationToken;
        using var anonymous = await http.GetAsync("/icon/session-1", ct);
        Assert.AreEqual(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", url.Fragment[1..]);
        using var response = await http.GetAsync("/icon/session-1", ct);
        response.EnsureSuccessStatusCode();
        Assert.AreEqual("image/png", response.Content.Headers.ContentType?.MediaType);
        CollectionAssert.AreEqual(png, await response.Content.ReadAsByteArrayAsync(ct));
        icons.Clear();
        using var expired = await http.GetAsync("/icon/session-1", ct);
        Assert.AreEqual(HttpStatusCode.NotFound, expired.StatusCode);
    }

    [TestMethod, Timeout(10000, CooperativeCancellation = true)]
    public async Task AuthenticatedAvatarUsesOnlyTheCurrentCacheMapping()
    {
        string file = Path.GetTempFileName();
        try
        {
            byte[] image = [137, 80, 78, 71, 13, 10, 26, 10];
            CancellationToken ct = TestContext.CancellationToken;
            await File.WriteAllBytesAsync(file, image, ct);
            ConcurrentDictionary<string, string> paths = new();
            paths["session-7"] = file;
            using CompanionServer server = Start(avatarPath: paths.GetValueOrDefault);
            Uri url = new(server.OpenUrl);
            using HttpClient http = new() { BaseAddress = url };
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", url.Fragment[1..]);
            using HttpResponseMessage response = await http.GetAsync("/avatar/session-7", ct);
            response.EnsureSuccessStatusCode();
            Assert.AreEqual("image/png", response.Content.Headers.ContentType?.MediaType);
            CollectionAssert.AreEqual(image, await response.Content.ReadAsByteArrayAsync(ct));
            paths.Clear();
            using HttpResponseMessage expired = await http.GetAsync("/avatar/session-7", ct);
            Assert.AreEqual(HttpStatusCode.NotFound, expired.StatusCode);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [TestMethod, Timeout(10000, CooperativeCancellation = true)]
    public async Task WebSocketRequiresMatchingOriginAndBothProtocols()
    {
        using CompanionServer server = Start();
        Uri url = new(server.OpenUrl);
        string origin = url.GetLeftPart(UriPartial.Authority);
        string credential = "token." + url.Fragment[1..];
        await RejectAsync(null, "miaonet.v1", credential);
        await RejectAsync("https://example.invalid", "miaonet.v1", credential);
        await RejectAsync(origin, "miaonet.v1");
        await RejectAsync(origin, "miaonet.v1", "token.wrong");
        await RejectAsync(origin, "miaonet.v2", credential);

        async Task RejectAsync(string? requestOrigin, params string[] protocols)
        {
            using ClientWebSocket socket = new();
            if (requestOrigin is not null)
                socket.Options.SetRequestHeader("Origin", requestOrigin);
            foreach (string protocol in protocols)
                socket.Options.AddSubProtocol(protocol);
            await Assert.ThrowsAsync<WebSocketException>(() => socket.ConnectAsync(SocketUrl(url), TestContext.CancellationToken));
        }
    }

    [TestMethod, Timeout(10000, CooperativeCancellation = true)]
    public async Task FragmentedUtf8AtLimitIsDeliveredInOrderAndRepliesUseWebJson()
    {
        List<string> events = [];
        TaskCompletionSource done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using CompanionServer server = Start(
            connected: _ => events.Add("connected"),
            received: (peer, text) =>
            {
                events.Add(text);
                peer.Send(new { DisplayName = "player", Optional = (string?)null });
            },
            disconnected: _ => { events.Add("disconnected"); done.SetResult(); }
        );
        CancellationToken ct = TestContext.CancellationToken;
        using ClientWebSocket socket = new();
        await ConnectAsync(socket, server, ct);
        Assert.AreEqual("miaonet.v1", socket.SubProtocol);
        string message = "\"" + new string('a', 4091) + "猫\"";
        byte[] data = Encoding.UTF8.GetBytes(message);
        await socket.SendAsync(data.AsMemory(0, 4093), WebSocketMessageType.Text, false, ct);
        await socket.SendAsync(data.AsMemory(4093), WebSocketMessageType.Text, true, ct);

        byte[] buffer = new byte[256];
        int length = 0;
        ValueWebSocketReceiveResult result;
        do
        {
            result = await socket.ReceiveAsync(buffer.AsMemory(length), ct);
            Assert.AreEqual(WebSocketMessageType.Text, result.MessageType);
            length += result.Count;
        } while (!result.EndOfMessage);
        using JsonDocument reply = JsonDocument.Parse(buffer.AsMemory(0, length));
        Assert.AreEqual("player", reply.RootElement.GetProperty("displayName").GetString());
        Assert.AreEqual(JsonValueKind.Null, reply.RootElement.GetProperty("optional").ValueKind);
        await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, null, ct);
        await done.Task.WaitAsync(ct);
        CollectionAssert.AreEqual(new[] { "connected", message, "disconnected" }, events);
    }

    [TestMethod, Timeout(10000, CooperativeCancellation = true)]
    public async Task OversizedFragmentedMessageClosesPeerWithoutDelivery()
    {
        int delivered = 0;
        using CompanionServer server = Start(received: (_, _) => Interlocked.Increment(ref delivered));
        using ClientWebSocket socket = new();
        CancellationToken ct = TestContext.CancellationToken;
        await ConnectAsync(socket, server, ct);
        byte[] data = Encoding.UTF8.GetBytes(new string(' ', 4096) + "0");
        await socket.SendAsync(data.AsMemory(0, 4096), WebSocketMessageType.Text, false, ct);
        await socket.SendAsync(data.AsMemory(4096), WebSocketMessageType.Text, true, ct);
        WebSocketReceiveResult close = await socket.ReceiveAsync(new ArraySegment<byte>(new byte[128]), ct);
        Assert.AreEqual(WebSocketCloseStatus.MessageTooBig, close.CloseStatus);
        Assert.AreEqual(0, delivered);
    }

    [TestMethod, Timeout(10000, CooperativeCancellation = true)]
    public async Task DisposeDisconnectsIdlePeerAndAllowsLateSends()
    {
        TaskCompletionSource<CompanionPeer> connected = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource<CompanionPeer> disconnected = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using CompanionServer server = Start(connected.SetResult, disconnected: disconnected.SetResult);
        using ClientWebSocket socket = new();
        CancellationToken ct = TestContext.CancellationToken;
        await ConnectAsync(socket, server, ct);
        CompanionPeer peer = await connected.Task.WaitAsync(ct);
        server.Dispose();
        server.Dispose();
        Assert.AreSame(peer, await disconnected.Task.WaitAsync(ct));
        Assert.IsTrue(peer.IsClosed);
        peer.Send(new { Late = true });
    }

    private static CompanionServer Start(
        Action<CompanionPeer>? connected = null,
        Action<CompanionPeer, string>? received = null,
        Action<CompanionPeer>? disconnected = null,
        Func<string, string?>? avatarPath = null,
        Func<string, byte[]?>? iconData = null
    )
    {
        return new CompanionServer(connected ?? (_ => { }), received ?? ((_, _) => { }),
            disconnected ?? (_ => { }), avatarPath ?? (_ => null), iconData ?? (_ => null), _ => { });
    }

    private static Uri SocketUrl(Uri url) => new($"ws://{url.Authority}/ws");

    private static Task ConnectAsync(ClientWebSocket socket, CompanionServer server, CancellationToken ct)
    {
        Uri url = new(server.OpenUrl);
        socket.Options.SetRequestHeader("Origin", url.GetLeftPart(UriPartial.Authority));
        socket.Options.AddSubProtocol("miaonet.v1");
        socket.Options.AddSubProtocol("token." + url.Fragment[1..]);
        return socket.ConnectAsync(SocketUrl(url), ct);
    }
}
