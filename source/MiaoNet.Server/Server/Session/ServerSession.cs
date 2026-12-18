using System.Diagnostics;
using System.Net.Sockets;
using System.Threading.Channels;
using MiaoNet.Shared;
using Microsoft.Extensions.Logging;

namespace MiaoNet.Server;

[DebuggerDisplay("Player = {Player}")]
internal sealed class ServerSession : IPlayerEndpoint
{
    private readonly ILogger<ServerSession> logger;
    private readonly Func<ServerPlayer, PacketEnvelope, IContextualPacket, ValueTask> packetHandler;
    private readonly ServerConnectionTransport transport;
    private readonly ServerRequestManager requests;

    private readonly INetworkConnection networkConnection;
    private readonly CancellationTokenSource cts;
    private readonly CancellationTokenSource processingCts;
    private readonly TimeSpan disconnectTimeout;

    private readonly Channel<EnvelopedPacket> sendChannel;
    private readonly object sendLock = new();
    private readonly TaskCompletionSource disconnectRequested = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool acceptingPackets = true;

    public ServerPlayer Player { get; }

    internal ServerSession(
        INetworkConnection networkConnection,
        ServerChannel channel,
        int playerID,
        PlayerInfo playerInfo,
        LanguageCode languageCode,
        ILoggerFactory loggerFactory,
        ServerConnectionOptions options,
        Func<ServerPlayer, PacketEnvelope, IContextualPacket, ValueTask> packetHandler,
        MiaoMetricsService metricsService
    ) : this(networkConnection, channel, playerID, playerInfo, languageCode, loggerFactory, options, packetHandler, metricsService,
        Channel.CreateUnbounded<EnvelopedPacket>(new UnboundedChannelOptions { SingleReader = true }))
    {
    }

    internal ServerSession(
        INetworkConnection networkConnection,
        ServerChannel channel,
        int playerID,
        PlayerInfo playerInfo,
        LanguageCode languageCode,
        ILoggerFactory loggerFactory,
        ServerConnectionOptions options,
        Func<ServerPlayer, PacketEnvelope, IContextualPacket, ValueTask> packetHandler,
        MiaoMetricsService metricsService,
        Channel<EnvelopedPacket> sendChannel
    )
    {
        logger = loggerFactory.CreateLogger<ServerSession>();
        this.packetHandler = packetHandler;
        this.networkConnection = networkConnection;
        cts = new CancellationTokenSource();
        processingCts = CancellationTokenSource.CreateLinkedTokenSource(cts.Token);
        disconnectTimeout = options.DisconnectTimeout;
        this.sendChannel = sendChannel;
        Player = new ServerPlayer(channel, playerID, playerInfo, languageCode, this);
        string playerName = Player.ToString();
        transport = new(networkConnection, playerName, loggerFactory.CreateLogger<ServerConnectionTransport>(), options, metricsService, sendChannel.Reader);
        requests = new(playerName, loggerFactory.CreateLogger<ServerRequestManager>());
    }

    internal ConnectionRun Start()
    {
        var token = cts.Token;
        Task receivingTask = transport.ReceiveAsync(token);
        Task sendingTask = transport.SendAsync(token);
        Task processingTask = transport.ProcessAsync(HandlePacketAsync, processingCts.Token);
        return new(processingTask, CompleteAsync(receivingTask, sendingTask, processingTask));
    }

    private async Task CompleteAsync(Task receivingTask, Task sendingTask, Task processingTask)
    {
        try
        {
            await Task.WhenAny(receivingTask, processingTask, sendingTask, disconnectRequested.Task);
            if (disconnectRequested.Task.IsCompleted)
            {
                try
                {
                    await sendingTask.WaitAsync(disconnectTimeout);
                }
                catch (TimeoutException)
                {
                    logger.LogWarning(AppEvents.Connection, "Disconnect notification timed out for {player}.", Player);
                    networkConnection.Shutdown();
                }
            }
        }
        finally
        {
            lock (sendLock)
            {
                acceptingPackets = false;
                sendChannel.Writer.TryComplete();
            }
            await cts.CancelAsync();
            await ObserveTasksAsync(receivingTask, processingTask, sendingTask);
            requests.EndSession();
            networkConnection.Dispose();
            logger.LogInformation(AppEvents.Connection, "Connection closed for {player}.", Player);
        }
    }

    private async Task ObserveTasksAsync(params Task[] tasks)
    {
        try
        {
            await Task.WhenAll(tasks);
        }
        catch (IOException ioe)
        when (ioe.InnerException is SocketException { SocketErrorCode: SocketError.ConnectionReset or SocketError.ConnectionAborted } e)
        {
            logger.LogInformation(AppEvents.Connection, "Connection aborted for {player}.", Player);
        }
        catch (OperationCanceledException)
        {
            logger.LogDebug(AppEvents.Connection, "Connection handling cancelled for {player}.", Player);
        }
        catch (Exception e)
        {
            logger.LogError(AppEvents.Connection, e, "Connection handling failed for {player}.", Player);
        }
    }

    public void Disconnect(DisconnectReason reason, string? message = null)
    {
        lock (sendLock)
        {
            if (!acceptingPackets)
                return;

            acceptingPackets = false;
            bool queued = sendChannel.Writer.TryWrite(new(default, new PacketDisconnected(reason, message)));
            Debug.Assert(queued);
            sendChannel.Writer.TryComplete();
            disconnectRequested.TrySetResult();
        }
        processingCts.Cancel();
    }

    public bool TryQueuePacket(PacketEnvelope envelope, IContextualPacket packet)
    {
        lock (sendLock)
            return acceptingPackets && sendChannel.Writer.TryWrite(new(envelope, packet));
    }

    public bool TryRequest<TResponse>(
        IPacketRequest<TResponse> packet,
        Action<ServerRequestResult<TResponse>> completion,
        TimeSpan timeout,
        CancellationToken cancellationToken = default
    ) where TResponse : IPacketResponse
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(timeout, TimeSpan.Zero);
        int id = default;
        Task? deadline = null;
        ServerRequestResultKind immediate = ServerRequestResultKind.Canceled;
        lock (sendLock)
        {
            if (!acceptingPackets)
                return false;
            if (!cancellationToken.IsCancellationRequested)
            {
                if (!requests.TryRegister(completion, timeout, cancellationToken, out id, out var delay))
                    immediate = ServerRequestResultKind.RequestLimitExceeded;
                else if (!sendChannel.Writer.TryWrite(new(PacketEnvelope.FromRequest(id), packet)))
                {
                    requests.CancelUnsent(id);
                    return false;
                }
                else
                    deadline = delay;
            }
        }
        if (deadline is null)
            requests.Notify(completion, new(immediate));
        else
            _ = requests.ObserveDeadlineAsync(id, deadline);
        return true;
    }

    public Task<ServerRequestResult<TResponse>> RequestAsync<TResponse>(
        IPacketRequest<TResponse> packet, TimeSpan timeout, CancellationToken cancellationToken = default
    ) where TResponse : IPacketResponse
    {
        TaskCompletionSource<ServerRequestResult<TResponse>> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!TryRequest(packet, completion.SetResult, timeout, cancellationToken))
            completion.SetResult(new(ServerRequestResultKind.ConnectionEnded));
        return completion.Task;
    }

    internal async ValueTask HandlePacketAsync(PacketEnvelope envelope, IContextualPacket packet)
    {
        if (!envelope.IsResponse)
        {
            await packetHandler(Player, envelope, packet);
            return;
        }

        IPacketResponse response = (IPacketResponse)packet;
        var result = requests.CompleteResponse(envelope.RequestID, response, out var expectedResponseType);
        if (result == ServerRequestManager.ResponseLookupResult.UnexpectedResponseType)
        {
            logger.LogError(
                AppEvents.Connection,
                "Received response {type} for request {rid} from {p}; expected {expectedType}.",
                packet.GetType(),
                envelope.RequestID,
                Player,
                expectedResponseType
            );
            Disconnect(DisconnectReason.InvalidPacket);
        }
        else if (result == ServerRequestManager.ResponseLookupResult.UnknownRequest)
        {
            logger.LogWarning(
                AppEvents.Connection,
                "Received unknown response {rid} from {p}, type is {type}.",
                envelope.RequestID,
                Player,
                packet.GetType()
            );
        }
    }
}
