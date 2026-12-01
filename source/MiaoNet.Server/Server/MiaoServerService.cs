using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Security.Authentication;
using MiaoNet.Shared;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MiaoNet.Server;

public sealed partial class MiaoServerService : BackgroundService, IMiaoServerService
{
    private static readonly ArrayPool<byte> pool = ArrayPool<byte>.Shared;

    private readonly ILogger<MiaoServerService> logger;
    private readonly MiaoClientConnectionFactory connectionFactory;
    private readonly MiaoServerOptions options;
    private readonly IOptionsMonitor<AnnouncementsOptions> announcementsMonitor;
    private readonly IOptionsMonitor<ChatChannelOptions> chatChannelOptions;
    private readonly IDisposable? announcementsChangeSubscription;
    private readonly IMiaoAuthenticator authenticator;
    private readonly MiaoMetricsService miaoMetricsService;

    private readonly PacketDispatcher packetDispatcher;

    private readonly INetworkListener networkListener;

    private readonly PeriodicTimer pingTimer;
    private readonly Stopwatch stopwatch;

    private readonly ReaderWriterLockSlim stateLock;
    private readonly ServerState serverState;
    private readonly IReadOnlyList<ServerChatChannel> chatChannels;
    private readonly Dictionary<int, ServerChatChannel> chatChannelsById;

    public ServerState ServerState => serverState;

    public int DisconnectTimeout => options.DisconnectTimeout;

    public TimeSpan SendBatchInterval => TimeSpan.FromSeconds(1.0 / options.SendBatchFrequency);

    public int SendBatchSize => options.SendBatchSize;

    public TimeSpan RequestTimeout => TimeSpan.FromMilliseconds(options.RequestTimeout);

    public MiaoServerService(
        ILogger<MiaoServerService> logger,
        IOptions<MiaoServerOptions> options,
        IOptionsMonitor<AnnouncementsOptions> announcementsMonitor,
        IOptionsMonitor<ChatChannelOptions> chatChannelOptions,
        NetworkListenerFactory networkListenerFactory,
        MiaoClientConnectionFactory connectionFactory,
        IMiaoAuthenticator authenticator,
        MiaoMetricsService miaoMetricsService
    )
    {
        stateLock = new();
        serverState = new();
        chatChannels = ServerChatChannel.CreateDefaultChannels();
        chatChannelsById = chatChannels.ToDictionary(c => c.ID);

        PacketHandlerRegister register = new();
        RegisterPacketHandlers(register);
        packetDispatcher = new(register);

        this.logger = logger;
        this.connectionFactory = connectionFactory;
        this.authenticator = authenticator;
        this.options = options.Value;
        this.announcementsMonitor = announcementsMonitor;
        this.chatChannelOptions = chatChannelOptions;
        announcementsChangeSubscription = announcementsMonitor.OnChange(
            (_, _) => logger.LogInformation(AppEvents.Server, "Announcements options reloaded.")
        );
        networkListener = networkListenerFactory(this.options.ListenEndPoint);
        pingTimer = new(TimeSpan.FromMilliseconds(this.options.PingPeriod));
        stopwatch = Stopwatch.StartNew();
        this.miaoMetricsService = miaoMetricsService;
    }

    public override Task StartAsync(CancellationToken cancellationToken)
    {
        logger.LogInformation("MiaoNet Server v{v} starting...", Connection.Version.ToString(3));
        logger.LogInformation("Listening on {ep}.", options.ListenEndPoint);
        networkListener.Listen();
        return base.StartAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _ = HandleConnectionsHeartbeats(stoppingToken);
        while (true)
        {
            IPendingNetworkConnection pending = await networkListener.AcceptAsync(stoppingToken);
            var addr = pending.RemoteAddress;
            logger.LogInformation(AppEvents.Connection, "New client is trying to connect from {addr}.", addr);
            _ = HandlePendingConnectionAsync(pending, stoppingToken);
        }
    }

    public override void Dispose()
    {
        base.Dispose();
        announcementsChangeSubscription?.Dispose();
        pingTimer.Dispose();
    }

    private async Task HandleConnectionAsync(INetworkConnection connection, HandshakeResult handshakeResult)
    {
        miaoMetricsService.RecordSession();

        string addr = connection.RemoteAddress;
        try
        {
            // create the player
            var newPlayer = serverState.CreateNewPlayer(handshakeResult.PlayerInfo);
            logger.LogInformation(
                AppEvents.Connection,
                "{player} joined from {ep}.",
                newPlayer,
                addr
            );

            // create the connection
            MiaoClientConnection newConnection = connectionFactory(connection, newPlayer, this);

            // TODO add it to ctor?
            newConnection.SetNetMods(handshakeResult.HandshakeData.NetMods);

            // send the new player initial data
            PlayerInfo clientPlayerInfo = newConnection.Player.Info;

            ValueTask sendStateTask;
            Task tellOthersOneJoinedTask;

            // we need consistent players+channels list and also to modify it
            // so acquire a write lock here
            using (stateLock.AcquireWriteLock())
            {
                // fetch online players infos
                var channels = serverState.Channels
                    .Where(c => !c.Value.IsPrivate || c.Value.ID == newPlayer.Channel.ID)
                    .Select(c => new PacketClientInitial.Channel(c.Value.ID, c.Value.Info));

                // cross-channel players are name-only: only same-channel players get
                // their real location/global flags, everyone else gets empty placeholders.
                var playerInfos =
                    from pair in serverState.Players
                    let p = pair.Value.Player
                    let sameChannel = p.Channel.ID == newPlayer.Channel.ID
                    let hidden = p.Channel.IsPrivate && !sameChannel
                    select new PacketClientInitial.Player(
                        hidden ? ChannelInfo.PrivateChannelVirtualID : p.Channel.ID,
                        p.ID, p.Info,
                        sameChannel ? p.Location : PlayerLocation.Empty,
                        sameChannel ? p.GlobalFlags : PlayerGlobalFlags.None
                    );

                var language = handshakeResult.HandshakeData.LanguageCode;
                var strings = announcementsMonitor.CurrentValue[language];
                var channelStrings = chatChannelOptions.CurrentValue[language];
                var chatChannelInfos = chatChannels.Select(c => c.ToInfo(channelStrings)).ToList();
                PacketClientInitial packetClientInitial = new PacketClientInitial(
                    newPlayer.Channel.ID,
                    newPlayer.ID,
                    clientPlayerInfo,
                    channels.ToList(),
                    chatChannelInfos,
                    playerInfos.ToList(),
                    new(strings.PlayerJoined, strings.PlayerLeft),
                    strings.PlayerJoinMessage
                );

                // then send
                sendStateTask = newConnection.QueuePacketAsync(packetClientInitial);

                // other connections can see this player now
                serverState.AddPlayer(newConnection);

                // and then tell other clients a new player came
                if (newPlayer.Channel.IsPrivate)
                {
                    // if the new player is in private channel initially
                    // they are only visible to members of that channel
                    tellOthersOneJoinedTask = Task.WhenAll(
                        BroadcastToScopeExceptAsync(
                            new PacketPlayerJoined(newPlayer.Channel.ID, newPlayer.ID, newPlayer.Info),
                            newPlayer.Channel,
                            newPlayer.ID
                        ),
                        BroadcastToScopeExceptAsync(
                            new PacketPlayerJoined(ChannelInfo.PrivateChannelVirtualID, newPlayer.ID, newPlayer.Info),
                            serverState,
                            newPlayer.ID,
                            c => !newPlayer.Channel.Players.Contains(c)
                        )
                    );
                }
                else
                {
                    tellOthersOneJoinedTask = BroadcastToScopeExceptAsync(
                        new PacketPlayerJoined(newPlayer.Channel.ID, newPlayer.ID, newPlayer.Info),
                        serverState,
                        newPlayer.ID
                    );
                }
            }

            await sendStateTask;
            await tellOthersOneJoinedTask;

            // exchange data with this player
            await newConnection.HandleClientConnectAsync();

            // TODO don't do removing stuffs here
            using (stateLock.AcquireWriteLock())
            {
                serverState.RemovePlayer(newConnection);
            }
            // then, tell other clients this player left
            logger.LogInformation(AppEvents.Connection, "Finished handling client {player}.", newPlayer);
            await BroadcastAsync(new PacketPlayerLeft(newPlayer.ID));
        }
        catch (Exception e)
        {
            connection.Dispose();
            logger.LogError(
                AppEvents.Connection, e,
                "Exception occurred for {player}@{addr}.",
                handshakeResult.PlayerInfo,
                addr
            );
        }
    }

    private async Task HandleConnectionsHeartbeats(CancellationToken token)
    {
    Restart:
        try
        {
            List<(Task<TimeSpan?>, MiaoClientConnection)> list = new();
            List<Task> taskList = new();
            while (await pingTimer.WaitForNextTickAsync(token))
            {
                foreach (var (_, connection) in serverState.Players)
                    list.Add((PingFor(connection, options.HeartbeatTimeoutThreshold), connection));

                foreach (var item in list) taskList.Add(item.Item1);

                // TODO should we wait for all clients to response?
                await Task.WhenAll(taskList);

                // Latency is channel-scoped: each channel only receives the pings
                // of its own players, so cross-channel latency stays invisible.
                foreach (var group in list.GroupBy(t => t.Item2.Player.Channel))
                {
                    PacketPingData pingData = new(
                        group.Where(t => t.Item1.Result is not null)
                            .Select(t => (t.Item2.ID, (int)t.Item1.Result!.Value.TotalMilliseconds)
                    ).ToList());

                    await BroadcastToScopeAsync(pingData, group.Key);
                }

                async Task<TimeSpan?> PingFor(MiaoClientConnection connection, int timeout)
                {
                    TaskCompletionSource<TimeSpan?> responseTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
                    var start = stopwatch.Elapsed;
                    bool queued = await connection.RequestAsync(
                        new PacketPing(),
                        OnResponse,
                        TimeSpan.FromMilliseconds(timeout),
                        OnTimeout,
                        token
                    );
                    if (!queued)
                    {
                        logger.LogInformation(
                            AppEvents.Connection,
                            "{p} has too many pending requests, disconnecting.",
                            connection.Player
                        );
                        await connection.DisconnectAsync(DisconnectReason.Timeout);
                        return null;
                    }
                    return await responseTcs.Task.WaitAsync(token);

                    Task OnResponse(PacketPong pong)
                    {
                        responseTcs.TrySetResult(stopwatch.Elapsed - start);
                        return Task.CompletedTask;
                    }

                    async Task OnTimeout()
                    {
                        try
                        {
                            logger.LogInformation(AppEvents.Connection, "Heartbeat timed out for {p}.", connection.Player);
                            await connection.DisconnectAsync(DisconnectReason.Timeout);
                        }
                        finally
                        {
                            responseTcs.TrySetResult(null);
                        }
                    }
                }

                list.Clear();
                taskList.Clear();
            }
        }
        catch (OperationCanceledException e)
        when (e.CancellationToken == token)
        {
            logger.LogInformation(AppEvents.Server, "Heartbeat task cancelled.");
        }
        catch (Exception e)
        {
            // wait what
            logger.LogCritical(AppEvents.Server, e, "Connection heartbeat handler is down, restarting...");
            // we'd better not to make the server down too...
            goto Restart;
        }
    }

    #region tons of broadcasting

    private static Task BroadcastToAsync(
        PacketEnvelope envelope,
        IContextualPacket packet,
        IEnumerable<MiaoClientConnection> connections,
        Predicate<MiaoClientConnection> predicate
    )
    {
        List<Task>? bounded = null;
        foreach (var connection in connections.Where(c => predicate(c)))
        {
            if (!connection.TryQueuePacket(envelope, packet))
            {
                (bounded ??= new()).Add(connection.QueuePacketAsync(envelope, packet).AsTask());
            }
        }

        if (bounded is not null)
            return Task.WhenAll(bounded);
        return Task.CompletedTask;
    }

    private static Task BroadcastToScopeAsync(
        IContextualPacket packet,
        IPlayerScope scope,
        PacketEnvelope envelope = default
    ) => BroadcastToAsync(envelope, packet, scope.Players, _ => true);

    private static Task BroadcastToScopeAsync(
        IContextualPacket packet,
        IPlayerScope scope,
        Predicate<MiaoClientConnection> predicate,
        PacketEnvelope envelope = default
    ) => BroadcastToAsync(envelope, packet, scope.Players, predicate);

    private static Task BroadcastToScopeExceptAsync(
        IContextualPacket packet,
        IPlayerScope scope,
        int excludedPlayerID,
        PacketEnvelope envelope = default
    ) => BroadcastToAsync(envelope, packet, scope.Players, c => c.ID != excludedPlayerID);

    private static Task BroadcastToScopeExceptAsync(
        IContextualPacket packet,
        IPlayerScope scope,
        int excludedPlayerID,
        Predicate<MiaoClientConnection> predicate,
        PacketEnvelope envelope = default
    ) => BroadcastToAsync(envelope, packet, scope.Players, c => c.ID != excludedPlayerID && predicate(c));

    public Task BroadcastAsync(IContextualPacket packet, PacketEnvelope envelope = default)
        => BroadcastToScopeAsync(packet, serverState, envelope);

    #endregion

    public async ValueTask HandlePacketAsync(MiaoClientConnection connection, PacketEnvelope envelope, IContextualPacket packet)
    {
        if (packet is PacketNetMod netMod)
        {
            await ForwardNetModPacketAsync(connection, envelope, netMod);
            return;
        }

        if (envelope.IsResponse)
        {
            var handler = connection.TakeResponseHandler(envelope.RequestID);
            if (handler is null)
            {
                logger.LogWarning(
                    AppEvents.Connection,
                    "Received unknown response {rid} from {p}, type is {type}.",
                    envelope.RequestID,
                    connection.Player,
                    packet.GetType()
                );
                return;
            }
            await handler((IPacketResponse)packet);
        }
        else
        {
            bool handled = await packetDispatcher.DispatchPacketAsync(connection, envelope, packet);
            if (!handled)
            {
                logger.LogWarning(
                    AppEvents.Connection,
                    "Received unhandled packet from {player}: {pc}.",
                    connection.Player,
                    packet.GetType()
                );
            }
        }
    }
}
