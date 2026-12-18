using System.Threading.Channels;
using MiaoNet.Server;
using MiaoNet.Shared;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace MiaoNet.UnitTest;

[TestClass]
public sealed class ServerConnectionDispatcherTests
{
    [TestMethod]
    public async Task ShutdownSignalsHandedOffConnectionAndWaitsForCleanup()
    {
        TestNetworkListener listener = new();
        TestPendingConnection pending = new();
        listener.Enqueue(pending);
        TaskCompletionSource connectionStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource releaseConnection = new(TaskCreationOptions.RunContinuationsAsynchronously);
        bool connectionTokenCanceled = false;
        ServerConnectionDispatcher dispatcher = new(
            NullLogger<ServerConnectionDispatcher>.Instance,
            listener,
            (_, _) => Task.FromResult<HandshakeResult?>(CreateHandshakeResult()),
            Options.Create(new MiaoServerOptions { HandshakeTimeout = 5000 }),
            async (_, _, token) =>
            {
                using CancellationTokenRegistration registration = token.Register(() => connectionTokenCanceled = true);
                connectionStarted.SetResult();
                await releaseConnection.Task;
            }
        );
        using CancellationTokenSource stopping = new();

        Task run = dispatcher.RunAsync(stopping.Token);
        await connectionStarted.Task.WaitAsync(TimeSpan.FromSeconds(2));
        stopping.Cancel();
        await listener.Stopped.Task.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.IsFalse(run.IsCompleted);
        Assert.IsTrue(pending.Disposed);
        releaseConnection.SetResult();
        await run.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.IsTrue(connectionTokenCanceled);
        Assert.IsTrue(pending.Disposed);
    }

    [TestMethod]
    public async Task ShutdownCancelsAnInProgressHandshakeAndDisposesPendingConnection()
    {
        TestNetworkListener listener = new();
        TestPendingConnection pending = new(waitForCancellation: true);
        listener.Enqueue(pending);
        ServerConnectionDispatcher dispatcher = new(
            NullLogger<ServerConnectionDispatcher>.Instance,
            listener,
            (_, _) => throw new AssertFailedException("Handshake should not start after cancellation."),
            Options.Create(new MiaoServerOptions { HandshakeTimeout = 5000 }),
            (_, _, _) => Task.CompletedTask
        );
        using CancellationTokenSource stopping = new();

        Task run = dispatcher.RunAsync(stopping.Token);
        await pending.CompletionStarted.Task.WaitAsync(TimeSpan.FromSeconds(2));
        stopping.Cancel();
        await run.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.IsTrue(pending.CompletionCanceled);
        Assert.IsTrue(pending.Disposed);
    }

    [TestMethod]
    public async Task ListenerFailureCancelsAndWaitsForActiveConnectionTasks()
    {
        TestNetworkListener listener = new(failAfterFirstAccept: true);
        TestPendingConnection pending = new();
        listener.Enqueue(pending);
        TaskCompletionSource connectionCanceled = new(TaskCreationOptions.RunContinuationsAsynchronously);
        ServerConnectionDispatcher dispatcher = new(
            NullLogger<ServerConnectionDispatcher>.Instance,
            listener,
            (_, _) => Task.FromResult<HandshakeResult?>(CreateHandshakeResult()),
            Options.Create(new MiaoServerOptions { HandshakeTimeout = 5000 }),
            async (_, _, token) =>
            {
                try
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, token);
                }
                catch (OperationCanceledException)
                {
                    connectionCanceled.SetResult();
                    throw;
                }
            }
        );

        await Assert.ThrowsAsync<IOException>(async () =>
            await dispatcher.RunAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(2))
        );

        Assert.IsTrue(pending.Disposed);
        Assert.IsTrue(connectionCanceled.Task.IsCompleted);
    }

    private static HandshakeResult CreateHandshakeResult()
    {
        PlayerInfo player = new(1, "test", string.Empty, string.Empty, Color.White);
        HandshakeData handshake = new("Test Client", LanguageCode.English, false, [], []);
        HandshakeAckData ack = new(AuthenticationResultType.Success, null, null);
        return new(player, handshake, ack);
    }

    private sealed class TestNetworkListener : INetworkListener
    {
        private readonly Channel<IPendingNetworkConnection> pending = Channel.CreateUnbounded<IPendingNetworkConnection>();
        private readonly bool failAfterFirstAccept;
        private int accepted;

        public TestNetworkListener(bool failAfterFirstAccept = false)
        {
            this.failAfterFirstAccept = failAfterFirstAccept;
        }

        public TaskCompletionSource Stopped { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Listen() { }

        public void Enqueue(IPendingNetworkConnection connection) => pending.Writer.TryWrite(connection);

        public async Task<IPendingNetworkConnection> AcceptAsync(CancellationToken cancellationToken = default)
        {
            if (Interlocked.Increment(ref accepted) == 1)
                return await pending.Reader.ReadAsync(cancellationToken);
            if (failAfterFirstAccept)
                throw new IOException("Listener failed.");
            Stopped.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            throw new InvalidOperationException("Canceled accept unexpectedly completed.");
        }
    }

    private sealed class TestPendingConnection : IPendingNetworkConnection
    {
        private readonly bool waitForCancellation;

        public TestPendingConnection(bool waitForCancellation = false)
        {
            this.waitForCancellation = waitForCancellation;
        }

        public bool Disposed { get; private set; }
        public bool CompletionCanceled { get; private set; }
        public TaskCompletionSource CompletionStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public string RemoteAddress => "test";
        public async Task<INetworkConnection?> CompleteAsync(CancellationToken cancellationToken)
        {
            CompletionStarted.SetResult();
            if (waitForCancellation)
            {
                try
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    CompletionCanceled = true;
                    throw;
                }
            }
            return new TestNetworkConnection();
        }
        public void Dispose() => Disposed = true;
    }

    private sealed class TestNetworkConnection : INetworkConnection
    {
        public string RemoteAddress => "test";
        public Stream Stream { get; } = new MemoryStream();
        public void Shutdown() { }
        public void Dispose() => Stream.Dispose();
    }
}
