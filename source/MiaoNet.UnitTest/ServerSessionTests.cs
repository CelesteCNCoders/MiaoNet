using System.Buffers;
using MiaoNet.Server;
using MiaoNet.Shared;
using Microsoft.Extensions.Logging.Abstractions;

namespace MiaoNet.UnitTest;

[TestClass]
public sealed class ServerSessionTests
{
    [TestMethod]
    public async Task PendingRequestIsRemovedAfterTimeout()
    {
        var session = CreateSession();
        var result = await session.RequestAsync(new PacketPing(), TimeSpan.FromMilliseconds(20)).WaitAsync(TimeSpan.FromSeconds(2));
        Assert.AreEqual(ServerRequestResultKind.TimedOut, result.Kind);
        await session.HandlePacketAsync(PacketEnvelope.ReplyTo(FirstRequestId), new PacketPong());
        Assert.IsTrue(session.TryQueuePacket(default, new PacketPing()));
    }

    [TestMethod]
    public async Task ResponseCancelsTimeoutHandler()
    {
        var session = CreateSession();
        var pending = session.RequestAsync(new PacketPing(), TimeSpan.FromSeconds(2));
        Assert.IsFalse(pending.IsCompleted);
        var pong = new PacketPong();
        await session.HandlePacketAsync(PacketEnvelope.ReplyTo(FirstRequestId), pong);
        var result = await pending;
        Assert.AreEqual(ServerRequestResultKind.Success, result.Kind);
        Assert.AreSame(pong, result.Response);
    }

    [TestMethod]
    public async Task PendingRequestsHaveACap()
    {
        var session = CreateSession();
        using CancellationTokenSource cancellation = new();

        var pending = Enumerable.Range(0, ServerRequestManager.MaxPendingRequests)
            .Select(_ => session.RequestAsync(new PacketPing(), TimeSpan.FromMinutes(1), cancellation.Token)).ToArray();
        List<ServerRequestResultKind> results = [];
        Assert.IsTrue(session.TryRequest(new PacketPing(), result => results.Add(result.Kind), TimeSpan.FromSeconds(1)));
        CollectionAssert.AreEqual(new[] { ServerRequestResultKind.RequestLimitExceeded }, results);
        cancellation.Cancel();
        foreach (var result in await Task.WhenAll(pending).WaitAsync(TimeSpan.FromSeconds(2)))
            Assert.AreEqual(ServerRequestResultKind.Canceled, result.Kind);
    }

    [TestMethod]
    public async Task CanceledRequestDoesNotSendOrConsumeAnID()
    {
        var session = CreateSession();
        var canceled = await session.RequestAsync(new PacketPing(), TimeSpan.FromSeconds(2), new CancellationToken(true));
        Assert.AreEqual(ServerRequestResultKind.Canceled, canceled.Kind);
        var next = session.RequestAsync(new PacketPing(), TimeSpan.FromSeconds(2));
        await session.HandlePacketAsync(PacketEnvelope.ReplyTo(FirstRequestId), new PacketPong());
        Assert.AreEqual(ServerRequestResultKind.Success, (await next).Kind);
    }

    [TestMethod]
    public async Task DisconnectWritesNotificationBeforeCancellingConnection()
    {
        var network = new FakeNetworkConnection(new BlockingReadStream());
        var session = CreateSession(network);
        ConnectionRun run = session.Start();

        session.Disconnect(DisconnectReason.Kicked, "test");
        await run.Completion.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.IsGreaterThan(0, network.Recording.Written.Length);
        var packets = ReadPackets(network.Recording.Written, new TestPacketSerializationContext());
        var notification = (PacketDisconnected)packets.Single();
        Assert.AreEqual(DisconnectReason.Kicked, notification.Reason);
        Assert.AreEqual("test", notification.Message);
        Assert.IsFalse(session.TryQueuePacket(default, new PacketPing()));
    }

    [TestMethod]
    public async Task ConcurrentDisconnectRequestsWriteOnlyOneNotification()
    {
        var network = new FakeNetworkConnection(new BlockingReadStream());
        var session = CreateSession(network);
        Assert.IsTrue(session.TryQueuePacket(default, new PacketPing()));
        ConnectionRun run = session.Start();

        await Task.WhenAll(Enumerable.Range(0, 32).Select(_ => Task.Run(
            () => session.Disconnect(DisconnectReason.Kicked, "concurrent")
        )));
        await run.Completion.WaitAsync(TimeSpan.FromSeconds(2));

        var packets = ReadPackets(network.Recording.Written, new TestPacketSerializationContext());
        Assert.HasCount(2, packets);
        Assert.IsInstanceOfType<PacketPing>(packets[0]);
        Assert.AreEqual("concurrent", ((PacketDisconnected)packets[1]).Message);
        Assert.IsFalse(session.TryQueuePacket(default, new PacketPing()));
    }

    [TestMethod]
    public async Task DisconnectWriteTimeoutClosesConnectionLifecycle()
    {
        var network = new FakeNetworkConnection(new BlockingReadStream(blockWrites: true));
        var session = CreateSession(network, disconnectTimeout: TimeSpan.FromMilliseconds(30));
        ConnectionRun run = session.Start();

        session.Disconnect(DisconnectReason.Kicked, "test");
        await run.Completion.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.IsTrue(network.ShutdownCalled);
    }

    [TestMethod]
    public async Task HandlerCanRequestDisconnectAndStopsRemainingBufferedPackets()
    {
        ByteArrayBufferWriter input = new();
        var context = new TestPacketSerializationContext();
        PacketFraming.WritePacket(input, default, new PacketPing(), context);
        PacketFraming.WritePacket(input, default, new PacketPing(), context);
        var network = new FakeNetworkConnection(new BlockingReadStream(input: input.WrittenMemory.ToArray()));
        int handled = 0;
        var session = CreateSession(network, handler: (client, _, _) =>
        {
            handled++;
            client.Endpoint.Disconnect(DisconnectReason.InvalidPacket);
            return ValueTask.CompletedTask;
        });

        ConnectionRun run = session.Start();
        await run.Completion.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.AreEqual(1, handled);
        Assert.HasCount(1, ReadPackets(network.Recording.Written, context));
    }

    [TestMethod]
    public async Task ExternalDisconnectWaitsForCurrentHandlerBeforeRemovingPlayer()
    {
        ByteArrayBufferWriter input = new();
        PacketFraming.WritePacket(input, default, new PacketPing(), new TestPacketSerializationContext());
        var stream = new BlockingReadStream(blockWrites: true, input: input.WrittenMemory.ToArray());
        var network = new FakeNetworkConnection(stream);
        TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource finishHandler = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource removed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var session = CreateSession(network, disconnectTimeout: TimeSpan.FromSeconds(2), handler: async (_, _, _) =>
        {
            entered.SetResult();
            await finishHandler.Task;
        });
        bool released = false;
        ServerConnectionLifecycle lifecycle = new(removed.SetResult, () => released = true);
        lifecycle.MarkRegistered();
        ConnectionRun run = session.Start();
        Task lifetime = lifecycle.RunAsync(run);

        await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        session.Disconnect(DisconnectReason.Kicked);
        Assert.IsFalse(removed.Task.IsCompleted);
        finishHandler.SetResult();
        await removed.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.IsFalse(run.Completion.IsCompleted);
        Assert.IsFalse(released);

        stream.AllowWrites.SetResult();
        await lifetime.WaitAsync(TimeSpan.FromSeconds(2));
        lifecycle.Finish();
        Assert.IsTrue(released);
    }

    [TestMethod]
    public async Task RequestsAfterDisconnectAreRejectedWithoutPendingTimeouts()
    {
        var session = CreateSession();
        session.Disconnect(DisconnectReason.Kicked);
        int callbacks = 0;
        Assert.IsFalse(session.TryRequest(new PacketPing(), _ => callbacks++, TimeSpan.FromSeconds(1)));
        var result = await session.RequestAsync(new PacketPing(), TimeSpan.FromSeconds(1));
        Assert.AreEqual(ServerRequestResultKind.ConnectionEnded, result.Kind);
        await session.HandlePacketAsync(PacketEnvelope.ReplyTo(FirstRequestId), new PacketPong());
        Assert.AreEqual(0, callbacks);
    }

    [TestMethod]
    public async Task NaturalDisconnectFinishesPendingRequestsWithoutWaitingForDisconnectDeadline()
    {
        var network = new FakeNetworkConnection();
        var session = CreateSession(network, disconnectTimeout: TimeSpan.FromMinutes(1));
        var pending = session.RequestAsync(new PacketPing(), TimeSpan.FromMinutes(2));

        ConnectionRun run = session.Start();
        await run.Completion.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.AreEqual(ServerRequestResultKind.ConnectionEnded, (await pending.WaitAsync(TimeSpan.FromSeconds(1))).Kind);
        await session.HandlePacketAsync(PacketEnvelope.ReplyTo(FirstRequestId), new PacketPong());
        Assert.IsFalse(session.TryQueuePacket(default, new PacketPing()));
    }

    [TestMethod]
    public async Task FailedDisconnectWriteStillStopsProcessingAndDisposesTransport()
    {
        var network = new FakeNetworkConnection(new BlockingReadStream(failWrites: true));
        var session = CreateSession(network, disconnectTimeout: TimeSpan.FromMinutes(1));
        session.Disconnect(DisconnectReason.Kicked);

        ConnectionRun run = session.Start();
        await Assert.ThrowsExactlyAsync<IOException>(
            () => run.Completion.WaitAsync(TimeSpan.FromSeconds(2)));

        Assert.IsTrue(network.Disposed);
        Assert.IsTrue(run.ProcessingStopped.IsCompletedSuccessfully);
    }

    private static List<IContextualPacket> ReadPackets(byte[] bytes, IPacketSerializationContext context)
    {
        ReadOnlySequence<byte> remaining = new(bytes);
        List<IContextualPacket> packets = new();
        while (ServerConnectionTransport.TryParsePacket(ref remaining, out var frame, context))
            packets.Add(frame.Packet);
        Assert.AreEqual(0L, remaining.Length);
        return packets;
    }

    internal static List<IContextualPacket> ParsePackets(byte[] bytes, IPacketSerializationContext context)
        => ReadPackets(bytes, context);

    private const int FirstRequestId = 1;

    private sealed class TestPacketSerializationContext : IPacketSerializationContext
    {
        public PooledStringManager PooledStringManager { get; } = new(KnownPooledStrings.All);
    }

    private static ServerSession CreateSession(
        FakeNetworkConnection? network = null,
        TimeSpan? disconnectTimeout = null,
        Func<ServerPlayer, PacketEnvelope, IContextualPacket, ValueTask>? handler = null
    )
    {
        ServerChannel channel = new(0, new ChannelInfo("test"));
        return new ServerSession(
            network ?? new FakeNetworkConnection(),
            channel, 1, new PlayerInfo(1, "test", string.Empty, string.Empty, Color.White),
            NullLoggerFactory.Instance,
            new(disconnectTimeout ?? TimeSpan.FromSeconds(3), TimeSpan.FromMilliseconds(5), 4096),
            handler ?? ((_, _, _) => ValueTask.CompletedTask),
            new MiaoMetricsService()
        );
    }

    private sealed class FakeNetworkConnection : INetworkConnection
    {
        private readonly RecordingStream stream;
        public FakeNetworkConnection(RecordingStream? stream = null) => this.stream = stream ?? new RecordingStream();
        public string RemoteAddress => "test";
        public Stream Stream => stream;
        public RecordingStream Recording => stream;
        public bool ShutdownCalled { get; private set; }
        public bool Disposed { get; private set; }
        public void Shutdown() => ShutdownCalled = true;
        public void Dispose()
        {
            Disposed = true;
            Stream.Dispose();
        }
    }

    private class RecordingStream : MemoryStream
    {
        public byte[] Written => ToArray();
    }

    private sealed class BlockingReadStream : RecordingStream
    {
        private readonly bool blockWrites;
        private readonly bool failWrites;
        private byte[]? input;
        public TaskCompletionSource AllowWrites { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public BlockingReadStream(bool blockWrites = false, byte[]? input = null, bool failWrites = false)
        {
            this.blockWrites = blockWrites;
            this.failWrites = failWrites;
            this.input = input;
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (input is not null)
            {
                int length = input.Length;
                input.CopyTo(buffer);
                input = null;
                return length;
            }
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return 0;
        }

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (failWrites)
                throw new IOException("Write failed.");
            if (blockWrites)
                await AllowWrites.Task.WaitAsync(cancellationToken);
            await base.WriteAsync(buffer, cancellationToken);
        }
    }
}
