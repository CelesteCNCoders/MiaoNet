using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using MiaoNet.ClientShared;
using MiaoNet.Shared;

namespace MiaoNet.UnitTest;

[TestClass]
public sealed class ConnectionSessionTests
{
    private static readonly TimeSpan Bound = TimeSpan.FromSeconds(10);

    private static ClientConnectionOptions OptionsFor(
        int port,
        TimeSpan? connectTimeout = null,
        TimeSpan? idleTimeout = null,
        Action<ConnectionEstablishStage>? stageChanged = null
    )
        => new(
            "127.0.0.1",
            port,
            new HandshakeData(0, false, [], []),
            CheckRevocation: false,
            ConnectTimeout: connectTimeout ?? TimeSpan.FromSeconds(5),
            IdleTimeout: idleTimeout ?? TimeSpan.FromSeconds(30)
        )
        {
            StageChanged = stageChanged,
        };

    [TestMethod]
    public async Task EstablishmentStages_RunOnOneDedicatedThread()
    {
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        ConcurrentQueue<int> callbackThreads = new();
        ConcurrentQueue<ConnectionEstablishStage> stages = new();
        int callerThread = Environment.CurrentManagedThreadId;
        Task serverTask = ServeOneClientAsync(listener);

        using var lifetime = MiaoNetSessionLifetime.Start(OptionsFor(port, stageChanged: stage =>
        {
            callbackThreads.Enqueue(Environment.CurrentManagedThreadId);
            stages.Enqueue(stage);
        }));
        await lifetime.Established.WaitAsync(Bound);

        Assert.IsGreaterThanOrEqualTo(5, callbackThreads.Count);
        int callbackThread = callbackThreads.First();
        Assert.IsTrue(callbackThreads.All(thread => thread == callbackThread));
        Assert.AreNotEqual(callerThread, callbackThread);
        CollectionAssert.AreEqual(
            new[]
            {
                ConnectionEstablishStage.Tcp,
                ConnectionEstablishStage.Tls,
                ConnectionEstablishStage.VersionCheck,
                ConnectionEstablishStage.Authenticating,
                ConnectionEstablishStage.Initializing,
            },
            stages.ToArray()
        );

        await lifetime.DisposeAsync().AsTask().WaitAsync(Bound);
        await serverTask.WaitAsync(Bound);
    }

    [TestMethod]
    public async Task IdleTimeout_EndsSessionWithoutInventingRemoteMessage()
    {
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        Task serverTask = ServeOneClientAsync(listener);

        using var lifetime = MiaoNetSessionLifetime.Start(OptionsFor(port, idleTimeout: TimeSpan.FromMilliseconds(150)));
        await lifetime.Established.WaitAsync(Bound);
        ConnectionEnd end = await lifetime.Completion.WaitAsync(Bound);
        Assert.AreEqual(ConnectionEndKind.IdleTimeout, end.Kind);
        Assert.IsNull(end.Message);
        Assert.IsNull(end.Error);

        await serverTask.WaitAsync(Bound);
    }

    [TestMethod]
    public async Task ResetConnection_EndsSessionAsAborted()
    {
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        TaskCompletionSource resetPeer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task serverTask = ServeOneClientAsync(
            listener,
            afterInitial: (_, _) => resetPeer.Task,
            resetAfterInitial: true
        );

        using var lifetime = MiaoNetSessionLifetime.Start(OptionsFor(port));
        await lifetime.Established.WaitAsync(Bound);
        resetPeer.SetResult();
        ConnectionEnd end = await lifetime.Completion.WaitAsync(Bound);

        Assert.AreEqual(ConnectionEndKind.ConnectionAborted, end.Kind);
        Assert.IsNotNull(end.Error);
        await serverTask.WaitAsync(Bound);
    }

    [TestMethod]
    public async Task RemoteDisconnect_PreservesServerMessage()
    {
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        Task serverTask = ServeOneClientAsync(
            listener,
            new PacketDisconnected(DisconnectReason.Kicked, "Server localized reason")
        );

        using var lifetime = MiaoNetSessionLifetime.Start(OptionsFor(port));
        ConnectionEnd end = await lifetime.Completion.WaitAsync(Bound);
        MiaoNetSession session = await lifetime.Established.WaitAsync(Bound);

        Assert.AreEqual(ConnectionEndKind.RemoteDisconnect, end.Kind);
        Assert.AreEqual(DisconnectReason.Kicked, end.RemoteReason);
        Assert.AreEqual("Server localized reason", end.Message);
        Assert.IsNull(end.Error);
        Assert.IsFalse(session.TryQueuePacket(new PacketPing()));
        await serverTask.WaitAsync(Bound);
    }

    [TestMethod]
    public async Task RemoteDisconnectWithoutMessage_KeepsMessageNull()
    {
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        Task serverTask = ServeOneClientAsync(
            listener,
            new PacketDisconnected(DisconnectReason.Timeout)
        );

        using var lifetime = MiaoNetSessionLifetime.Start(OptionsFor(port));
        await lifetime.Established.WaitAsync(Bound);
        ConnectionEnd end = await lifetime.Completion.WaitAsync(Bound);

        Assert.AreEqual(ConnectionEndKind.RemoteDisconnect, end.Kind);
        Assert.AreEqual(DisconnectReason.Timeout, end.RemoteReason);
        Assert.IsNull(end.Message);
        await serverTask.WaitAsync(Bound);
    }

    [TestMethod]
    public async Task EstablishedSession_CompletesAfterDispose()
    {
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;

        Task serverTask = ServeOneClientAsync(listener);

        using var lifetime = MiaoNetSessionLifetime.Start(OptionsFor(port));
        MiaoNetSession connection = await lifetime.Established.WaitAsync(Bound);
        Assert.AreEqual(1, connection.Initial.PlayerID);

        await lifetime.DisposeAsync().AsTask().WaitAsync(Bound);
        Assert.IsTrue(lifetime.Completion.IsCompletedSuccessfully, "DisposeAsync must wait for release.");
        ConnectionEnd end = await lifetime.Completion;
        Assert.AreEqual(ConnectionEndKind.Closed, end.Kind, $"End message: {end.Message}");

        await serverTask.WaitAsync(Bound);
    }

    [TestMethod]
    public async Task ConcurrentCloseRequests_CompleteOnceAndNeverThrow()
    {
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;

        Task serverTask = ServeOneClientAsync(listener);
        using var lifetime = MiaoNetSessionLifetime.Start(OptionsFor(port));
        MiaoNetSession connection = await lifetime.Established.WaitAsync(Bound);

        Parallel.For(0, 16, _ => lifetime.RequestClose());
        Assert.IsFalse(connection.TryQueuePacket(new PacketPing()));

        ConnectionEnd end = await lifetime.Completion.WaitAsync(Bound);
        Assert.AreEqual(ConnectionEndKind.Closed, end.Kind, $"End message: {end.Message}");
        lifetime.RequestClose();
        Assert.AreSame(end, await lifetime.Completion);

        await serverTask.WaitAsync(Bound);
    }

    [TestMethod]
    public async Task ClosingSession_CompletesOutstandingRequest()
    {
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;

        Task serverTask = ServeOneClientAsync(listener);
        using var lifetime = MiaoNetSessionLifetime.Start(OptionsFor(port));
        MiaoNetSession connection = await lifetime.Established.WaitAsync(Bound);

        Task<RequestResult<PacketBeTeleportedResponse>> request = connection.RequestAsync(
            new PacketBeTeleportedRequest(0),
            TimeSpan.FromSeconds(5),
            CancellationToken.None
        );

        lifetime.RequestClose();
        var lateRequest = connection.RequestAsync(new PacketBeTeleportedRequest(0), Bound);

        ConnectionEnd end = await lifetime.Completion.WaitAsync(Bound);
        Assert.AreSame(end, (await lateRequest.WaitAsync(Bound)).End);
        Assert.AreEqual(ConnectionEndKind.Closed, end.Kind, $"End message: {end.Message}");

        RequestResult<PacketBeTeleportedResponse> result = await request.WaitAsync(Bound);
        Assert.AreEqual(RequestResultKind.ConnectionEnded, result.Kind);
        Assert.AreSame(end, result.End);
        Assert.IsFalse(connection.TryQueuePacket(new PacketPing()));

        await serverTask.WaitAsync(Bound);
    }

    [TestMethod]
    public async Task CloseRacingInitialSnapshot_ReleasesWithoutConsumingEstablishment()
    {
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        TaskCompletionSource initialSent = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task peer = ServeOneClientAsync(listener, afterInitial: (_, _) =>
        {
            initialSent.SetResult();
            return Task.CompletedTask;
        });
        using var lifetime = MiaoNetSessionLifetime.Start(OptionsFor(port));
        await initialSent.Task.WaitAsync(Bound);
        lifetime.RequestClose();

        // A game unload may never poll Established again.
        ConnectionEnd end = await lifetime.Completion.WaitAsync(Bound);
        await peer.WaitAsync(Bound);
        if (lifetime.Established.IsCanceled)
        {
            Assert.AreEqual(ConnectionEndKind.Cancelled, end.Kind);
        }
        else
        {
            var session = await lifetime.Established.WaitAsync(Bound);
            Assert.AreEqual(ConnectionEndKind.Closed, end.Kind);
            Assert.IsFalse(session.TryQueuePacket(new PacketPing()));
        }
    }

    [TestMethod]
    public async Task CloseDuringTls_CancelsEstablishmentWithoutWaitingForTimeout()
    {
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;

        using CancellationTokenSource timeout = new(Bound);
        using var lifetime = MiaoNetSessionLifetime.Start(OptionsFor(port, connectTimeout: TimeSpan.FromMinutes(1)));
        using TcpClient peer = await listener.AcceptTcpClientAsync(timeout.Token);
        // Wait for the start of ClientHello, then leave the TLS handshake pending.
        await peer.GetStream().ReadExactlyAsync(new byte[Connection.HandshakeHeadLength + 1], timeout.Token);
        Assert.AreEqual(ConnectionEstablishStage.Tls, lifetime.Stage);
        lifetime.RequestClose();
        ConnectionEnd end = await lifetime.Completion.WaitAsync(timeout.Token);
        Assert.AreEqual(ConnectionEndKind.Cancelled, end.Kind);
        Assert.IsTrue(lifetime.Established.IsCanceled);
        Assert.IsNull(end.Error);
        Assert.IsNull(end.Message);
    }

    [TestMethod]
    public async Task ConnectTimeout_ReportsTimedOutFailureAtTlsStage()
    {
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        using CancellationTokenSource timeout = new(Bound);
        ConcurrentQueue<ConnectionEstablishStage> stages = new();
        using var lifetime = MiaoNetSessionLifetime.Start(OptionsFor(
            port, connectTimeout: TimeSpan.FromSeconds(2), stageChanged: stages.Enqueue));
        using TcpClient peer = await listener.AcceptTcpClientAsync(timeout.Token);
        ConnectionEnd end = await lifetime.Completion.WaitAsync(timeout.Token);
        ConnectionException exception = await Assert.ThrowsAsync<ConnectionException>(
            () => lifetime.Established.WaitAsync(timeout.Token));

        Assert.AreEqual(ConnectionEndKind.Error, end.Kind);
        Assert.AreSame(exception, end.Error);
        Assert.IsNull(end.Message);
        Assert.AreEqual(ConnectionFailureKind.TimedOut, exception.FailureKind);
        Assert.AreEqual(ConnectionEstablishStage.Tls, exception.Stage);
        CollectionAssert.AreEqual(
            new[] { ConnectionEstablishStage.Tcp, ConnectionEstablishStage.Tls },
            stages.ToArray()
        );
    }

    [TestMethod]
    public async Task AuthenticationDenied_FailsEstablishmentAndReleasesTransport()
    {
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        HandshakeAckData rejection = new(AuthenticationResultType.Suspended, null, "Access denied");
        Task peer = ServeOneClientAsync(listener, ack: rejection);
        using var lifetime = MiaoNetSessionLifetime.Start(OptionsFor(port));
        var exception = await Assert.ThrowsAsync<ConnectionException>(() => lifetime.Established.WaitAsync(Bound));
        ConnectionEnd end = await lifetime.Completion.WaitAsync(Bound);
        await peer.WaitAsync(Bound);

        Assert.AreEqual(ConnectionEstablishStage.Authenticating, exception.Stage);
        Assert.AreEqual(ConnectionFailureKind.AuthenticationFailed, exception.FailureKind);
        Assert.AreEqual(rejection.AuthenticationResultType, exception.AuthenticationResult);
        Assert.AreEqual(rejection.DeniedReason, exception.DeniedReason);
        Assert.AreSame(exception, end.Error);
        Assert.IsNull(end.Message);
    }

    [TestMethod]
    public async Task WrongResponseType_EndsRequestWithLocalProtocolError()
    {
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        Task peer = ServeOneClientAsync(listener, afterInitial: async (ssl, token) =>
        {
            TestSerializationContext context = new();
            var request = await PacketFraming.ReadPacketAsync(ssl, context, token);
            Assert.IsNotNull(request);
            Assert.IsInstanceOfType<PacketBeTeleportedRequest>(request.Value.Packet);
            ByteArrayBufferWriter reply = new(64);
            PacketFraming.WritePacket(reply, PacketEnvelope.ReplyTo(request.Value.Envelope.RequestID), new PacketPong(), context);
            await ssl.WriteAsync(reply.WrittenMemory, token);
        });
        using var lifetime = MiaoNetSessionLifetime.Start(OptionsFor(port));
        var session = await lifetime.Established.WaitAsync(Bound);
        var result = await session.RequestAsync(new PacketBeTeleportedRequest(0), Bound).WaitAsync(Bound);
        ConnectionEnd end = await lifetime.Completion.WaitAsync(Bound);
        await peer.WaitAsync(Bound);

        Assert.AreEqual(ConnectionEndKind.Error, end.Kind);
        Assert.IsInstanceOfType<InvalidDataException>(end.Error);
        Assert.IsNull(end.Message);
        Assert.AreSame(end, result.End);
    }

    private static async Task ServeOneClientAsync(
        TcpListener listener,
        PacketDisconnected? disconnect = null,
        HandshakeAckData? ack = null,
        Func<SslStream, CancellationToken, Task>? afterInitial = null,
        bool resetAfterInitial = false
    )
    {
        using CancellationTokenSource timeout = new(Bound);
        CancellationToken token = timeout.Token;
        using TcpClient client = await listener.AcceptTcpClientAsync(token);
        NetworkStream stream = client.GetStream();

        byte[] head = new byte[Connection.HandshakeHeadLength];
        await stream.ReadExactlyAsync(head, token);
        Assert.IsTrue(head.AsSpan().SequenceEqual(Connection.HandshakeHead.Span));

        // The client validates the embedded localhost certificate in Debug builds;
        // serve the same certificate so the thumbprint check passes.
        using Stream certStream = typeof(ConnectionSessionTests).Assembly.GetManifestResourceStream("localhost.pfx")!;
        using MemoryStream certBuffer = new();
        await certStream.CopyToAsync(certBuffer);
        using X509Certificate2 certificate = X509CertificateLoader.LoadPkcs12(
            certBuffer.ToArray(),
            password: null,
            X509KeyStorageFlags.Exportable
        );

        using SslStream ssl = new(stream, leaveInnerStreamOpen: false);
        await ssl.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
        {
            ServerCertificate = certificate,
            EnabledSslProtocols = Connection.AllowedSslProtocols,
            CertificateRevocationCheckMode = X509RevocationMode.NoCheck,
        }, token);

        byte[] versionBuffer = new byte[6];
        await ssl.ReadExactlyAsync(versionBuffer, token);
        await ssl.WriteAsync(new byte[] { 1 }, token);

        byte[] sizeBuffer = new byte[2];
        await ssl.ReadExactlyAsync(sizeBuffer, token);
        int size = BinaryPrimitives.ReadUInt16LittleEndian(sizeBuffer);
        byte[] handshakeBuffer = new byte[size];
        await ssl.ReadExactlyAsync(handshakeBuffer, token);

        ack ??= new(AuthenticationResultType.Success, null, null);
        ByteArrayBufferWriter ackFrame = new(32);
        PacketFraming.WriteSizePrefixed(ackFrame, ack);
        await ssl.WriteAsync(ackFrame.WrittenMemory, token);

        if (ack.AuthenticationResultType != AuthenticationResultType.Success)
        {
            await DrainAsync(ssl, token);
            return;
        }

        PacketClientInitial initial = new(
            channelID: 0,
            playerID: 1,
            selfPlayerInfo: new PlayerInfo(1, "Bruh", "", "", new Color(255, 255, 255)),
            channels: [],
            chatChannels: [],
            players: [],
            playerPresenceMessage: new PlayerPresenceMessage("", ""),
            joinMessage: ""
        );
        ByteArrayBufferWriter initialFrame = new(256);
        PacketFraming.WritePacket(initialFrame, default, initial, new TestSerializationContext());
        await ssl.WriteAsync(initialFrame.WrittenMemory, token);

        if (disconnect is not null)
        {
            ByteArrayBufferWriter disconnectFrame = new(64);
            PacketFraming.WritePacket(disconnectFrame, default, disconnect, new TestSerializationContext());
            await ssl.WriteAsync(disconnectFrame.WrittenMemory, token);
        }

        if (afterInitial is not null)
            await afterInitial(ssl, token);
        if (resetAfterInitial)
        {
            client.Client.LingerState = new LingerOption(true, 0);
            client.Client.Close();
            return;
        }
        await DrainAsync(ssl, token);
    }

    private static async Task DrainAsync(SslStream ssl, CancellationToken token)
    {
        byte[] drain = new byte[64];
        try
        {
            while (await ssl.ReadAsync(drain, token) > 0)
            {
            }
        }
        catch (IOException)
        {
            // Client shutdown ends the peer drain read.
        }
    }

    private sealed class TestSerializationContext : IPacketSerializationContext
    {
        public PooledStringManager PooledStringManager { get; } = new(KnownPooledStrings.All);
    }
}
