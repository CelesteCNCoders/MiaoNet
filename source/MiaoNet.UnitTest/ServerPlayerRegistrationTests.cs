using System.Buffers;
using MiaoNet.Server;
using MiaoNet.Shared;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging.Abstractions;

namespace MiaoNet.UnitTest;

[TestClass]
public sealed class ServerPlayerRegistrationTests
{
    [TestMethod]
    public void TickRateReachesOnlinePlayersAndSubsequentRegistrations()
    {
        using ServerState state = new();
        ServerAdministration admin = new(state, new(), NullLogger<ServerAdministration>.Instance);
        state.AddPlayer(CreateRecipient(state.MainChannel, 1, out var online));
        Assert.IsTrue(admin.TrySetTickRate(5));
        Assert.IsFalse(admin.TrySetTickRate(0));
        Assert.IsFalse(admin.TrySetTickRate(61));
        Assert.IsTrue(admin.TrySetTickRate(5));
        Assert.AreEqual(5, ((PacketTickRate)online.Packets.Single()).TickRate);
        Assert.AreEqual(5, admin.GetStatusSnapshot().TickRate);

        var registration = CreateRegistration(state);
        var player = CreateRecipient(state.MainChannel, 2, out var joining);
        ServerConnectionLifecycle lifecycle = new(() => registration.RemoveAndNotify(player), () => { });
        registration.Register(player, LanguageCode.English, lifecycle);
        var initial = (PacketClientInitial)joining.Packets.Single();
        var bytes = RefBinarySerialization.Serialize(initial);
        Assert.AreEqual(5, RefBinarySerialization.Deserialize<PacketClientInitial>(bytes).TickRate);
        lifecycle.Finish();
    }

    [TestMethod]
    public void RegistrationQueuesInitialSnapshotBeforePublicJoinNotification()
    {
        using ServerState state = new();
        ServerPlayerRegistration registration = CreateRegistration(state);
        ServerChannel channel = state.MainChannel;
        ServerPlayer player = CreateRecipient(channel, 1, out var joining);
        ServerPlayer other = CreateRecipient(channel, 2, out var recipient);
        state.AddPlayer(other);
        recipient.OnQueued = _ => Assert.IsInstanceOfType<PacketClientInitial>(joining.Packets.Single());
        ServerConnectionLifecycle lifecycle = new(() => registration.RemoveAndNotify(player), () => { });

        registration.Register(player, LanguageCode.English, lifecycle);
        Assert.AreEqual(player.ID, ((PacketClientInitial)joining.Packets.Single()).PlayerID);
        Assert.IsTrue(state.Players.ContainsKey(player.ID));
        Assert.AreEqual(player.ID, ((PacketPlayerJoined)recipient.Packets.Single()).PlayerID);

        recipient.OnQueued = null;
        lifecycle.Finish();
    }

    [TestMethod]
    public async Task InitialSnapshotHidesPrivatePlayersAcrossChannels()
    {
        using ServerState state = new();
        ServerPlayerRegistration registration = CreateRegistration(state);
        ServerChannel publicChannel = state.MainChannel;
        ServerChannel privateChannel = state.CreateNewChannel(new ChannelInfo("!secret"));
        state.AddChannel(privateChannel);
        ServerPlayer privatePlayer = CreateRecipient(privateChannel, 1, out var recipient);
        privatePlayer.Location = new PlayerLocation("Celeste/1a", AreaMode.Normal, "room");
        privatePlayer.GlobalFlags = PlayerGlobalFlags.Interactions;
        state.AddPlayer(privatePlayer);

        (ServerPlayer player, ServerSession session, FakeNetwork network) = CreatePlayer(publicChannel, 2,
            new PlayerInfo(2, "public", "", "", Color.White));
        ServerConnectionLifecycle lifecycle = new(() => registration.RemoveAndNotify(player), () => { });
        registration.Register(player, LanguageCode.SChinese, lifecycle);
        ConnectionRun run = session.Start();
        byte[] sent = await network.Written.Task.WaitAsync(TimeSpan.FromSeconds(2));
        PacketClientInitial initial = (PacketClientInitial)ParsePackets(sent)[0];

        PacketClientInitial.Player hidden = initial.Players.Single(p => p.PlayerID == privatePlayer.ID);
        Assert.AreEqual(ChannelInfo.PrivateChannelVirtualID, hidden.ChannelID);
        Assert.AreEqual(PlayerLocation.Empty, hidden.Location);
        Assert.AreEqual(PlayerGlobalFlags.None, hidden.GlobalFlags);
        Assert.IsFalse(initial.Channels.Any(c => c.ID == privateChannel.ID));
        Assert.AreEqual(ChannelInfo.MainChannelID, ((PacketPlayerJoined)recipient.Packets.Single()).ChannelID);

        player.Endpoint.Disconnect(DisconnectReason.Kicked);
        await run.Completion.WaitAsync(TimeSpan.FromSeconds(2));
        lifecycle.Finish();
        state.RemovePlayer(privatePlayer);
    }

    [TestMethod]
    public void PrivateChannelJoinUsesVirtualIdForOtherChannels()
    {
        using ServerState state = new();
        ServerPlayerRegistration registration = CreateRegistration(state);
        ServerChannel privateChannel = state.CreateNewChannel(new ChannelInfo("!secret"));
        state.AddChannel(privateChannel);
        ServerPlayer other = CreateRecipient(state.MainChannel, 1, out var outside);
        state.AddPlayer(other);
        ServerPlayer privateIncumbent = CreateRecipient(privateChannel, 3, out var inside);
        state.AddPlayer(privateIncumbent);
        ServerPlayer joining = CreateRecipient(privateChannel, 2, out var entrant);
        ServerConnectionLifecycle lifecycle = new(() => registration.RemoveAndNotify(joining), () => { });

        registration.Register(joining, LanguageCode.English, lifecycle);

        Assert.AreEqual(privateChannel.ID, ((PacketPlayerJoined)inside.Packets.Single()).ChannelID);
        Assert.AreEqual(ChannelInfo.PrivateChannelVirtualID, ((PacketPlayerJoined)outside.Packets.Single()).ChannelID);
        Assert.IsInstanceOfType<PacketClientInitial>(entrant.Packets.Single());
        Assert.IsTrue(state.Players.ContainsKey(joining.ID));

        lifecycle.Finish();
        state.RemovePlayer(other);
        state.RemovePlayer(privateIncumbent);
    }

    [TestMethod]
    public void RemovalAndLeftNotificationShareTheWriteLockTransaction()
    {
        using ServerState state = new();
        ServerPlayerRegistration registration = CreateRegistration(state);
        ServerPlayer removed = CreateRecipient(state.MainChannel, 1, out var departing);
        state.AddPlayer(removed);
        state.AddPlayer(CreateRecipient(state.MainChannel, 2, out var remaining));
        remaining.OnQueued = _ =>
        {
            Assert.IsTrue(state.StateLock.IsWriteLockHeld);
            Assert.IsFalse(state.Players.ContainsKey(removed.ID));
        };

        registration.RemoveAndNotify(removed);

        Assert.AreEqual(removed.ID, ((PacketPlayerLeft)remaining.Packets.Single()).PlayerID);
        Assert.IsEmpty(departing.Packets);
    }

    [TestMethod]
    public void InitialSnapshotQueueFailureDoesNotRegisterPlayer()
    {
        using ServerState state = new();
        ServerPlayerRegistration registration = CreateRegistration(state);
        state.AddPlayer(CreateRecipient(state.MainChannel, 2, out var recipient));
        (ServerPlayer player, _, _) = CreatePlayer(
            state.Channels[ChannelInfo.MainChannelID], 1, new PlayerInfo(1, "one", "", "", Color.White));
        ServerConnectionLifecycle lifecycle = new(() => registration.RemoveAndNotify(player), () => { });
        player.Endpoint.Disconnect(DisconnectReason.Kicked);

        Assert.ThrowsExactly<IOException>(() => registration.Register(player, LanguageCode.English, lifecycle));
        lifecycle.Finish();

        Assert.IsFalse(state.Players.ContainsKey(player.ID));
        Assert.IsEmpty(recipient.Packets);
    }

    private static ServerPlayerRegistration CreateRegistration(ServerState state) => new(
        state,
        ServerChatChannel.CreateDefaultChannels(),
        new TestOptionsMonitor<AnnouncementsOptions>(new()
        {
            English = new("joined", "left", "welcome"),
            SChinese = new("加入", "离开", "欢迎")
        }),
        new TestOptionsMonitor<ChatChannelOptions>(new()),
        new ServerPacketBroadcaster()
    );

    private static ServerPlayer CreateRecipient(ServerChannel channel, int id, out RecordingEndpoint endpoint)
    {
        endpoint = new RecordingEndpoint();
        return new ServerPlayer(channel, id, new PlayerInfo(id, $"player{id}", "", "", Color.White), endpoint);
    }

    private sealed class RecordingEndpoint : IPlayerEndpoint
    {
        public List<IContextualPacket> Packets { get; } = [];
        public Action<IContextualPacket>? OnQueued { get; set; }

        public bool TryQueuePacket(PacketEnvelope envelope, IContextualPacket packet)
        {
            Packets.Add(packet);
            OnQueued?.Invoke(packet);
            return true;
        }

        public void Disconnect(DisconnectReason reason, string? message = null) => throw new NotSupportedException();

        public bool TryRequest<TResponse>(IPacketRequest<TResponse> packet, Action<ServerRequestResult<TResponse>> completion,
            TimeSpan timeout, CancellationToken cancellationToken = default) where TResponse : IPacketResponse
            => throw new NotSupportedException();

        public Task<ServerRequestResult<TResponse>> RequestAsync<TResponse>(IPacketRequest<TResponse> packet,
            TimeSpan timeout, CancellationToken cancellationToken = default) where TResponse : IPacketResponse
            => throw new NotSupportedException();
    }

    private static (ServerPlayer Player, ServerSession Session, FakeNetwork Network) CreatePlayer(ServerChannel channel, int id, PlayerInfo info)
    {
        FakeNetwork network = new();
        ServerSession session = new(
            network,
            channel, id, info,
            Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance,
            new(TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(2), 4096),
            (_, _, _) => ValueTask.CompletedTask,
            new MiaoMetricsService()
        );
        return (session.Player, session, network);
    }

    private static List<IContextualPacket> ParsePackets(byte[] bytes)
    {
        TestPacketSerializationContext context = new();
        ReadOnlySequence<byte> remaining = new(bytes);
        List<IContextualPacket> packets = new();
        while (ServerConnectionTransport.TryParsePacket(ref remaining, out var frame, context))
            packets.Add(frame.Packet);
        return packets;
    }

    private sealed class TestPacketSerializationContext : IPacketSerializationContext
    {
        public PooledStringManager PooledStringManager { get; } = new(KnownPooledStrings.All);
    }

    private sealed class TestOptionsMonitor<T> : IOptionsMonitor<T> where T : class
    {
        public TestOptionsMonitor(T value) => CurrentValue = value;

        public T CurrentValue { get; }
        public T Get(string? name) => CurrentValue;
        public IDisposable OnChange(Action<T, string?> listener) => NoopDisposable.Instance;
    }

    private sealed class NoopDisposable : IDisposable
    {
        public static NoopDisposable Instance { get; } = new();
        public void Dispose() { }
    }

    private sealed class FakeNetwork : INetworkConnection
    {
        private readonly RecordingStream stream = new();
        public TaskCompletionSource<byte[]> Written => stream.Written;
        public string RemoteAddress => "test";
        public Stream Stream => stream;
        public void Shutdown() { }
        public void Dispose() => stream.Dispose();
    }

    private sealed class RecordingStream : MemoryStream
    {
        public TaskCompletionSource<byte[]> Written { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            => new(Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ContinueWith(_ => 0, cancellationToken));

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await base.WriteAsync(buffer, cancellationToken);
            Written.TrySetResult(ToArray());
        }
    }
}
