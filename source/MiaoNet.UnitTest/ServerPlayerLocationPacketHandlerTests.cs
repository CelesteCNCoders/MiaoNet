using System.Threading.Channels;
using MiaoNet.Server;
using MiaoNet.Shared;
using Microsoft.Extensions.Logging.Abstractions;

namespace MiaoNet.UnitTest;

[TestClass]
public sealed class ServerPlayerLocationPacketHandlerTests
{
    [TestMethod]
    public void SameMapRoomChangePreservesStateAndBroadcastsPresenceOnly()
    {
        ServerChannel channel = new(0, new ChannelInfo("main"));
        PlayerLocation oldLocation = new("map", AreaMode.Normal, "old-room");
        PlayerLocation newLocation = new("map", AreaMode.Normal, "new-room");
        PlayerState state = CreatePlayerState(new(1, 2));
        ServerPlayer sender = CreatePlayer(channel, 1, oldLocation, state, out _);
        ServerPlayer recipient = CreatePlayer(channel, 2, oldLocation, CreatePlayerState(default), out Channel<EnvelopedPacket> recipientQueue);

        CreateDispatcher().DispatchPacket(sender, default, new PacketPlayerLocationChanged(1, newLocation, null));

        Assert.AreEqual(newLocation, sender.Location);
        Assert.AreSame(state, sender.State);
        Assert.IsTrue(recipientQueue.Reader.TryRead(out EnvelopedPacket notificationEnvelope));
        PacketPlayerLocationChangedNotification notification = (PacketPlayerLocationChangedNotification)notificationEnvelope.Packet;
        Assert.AreEqual(newLocation, notification.Location);
        Assert.IsNull(notification.InitialState);
        Assert.AreEqual(sender.ID, notificationEnvelope.Envelope.SenderPlayerID);
    }

    [TestMethod]
    public void SameMapChangeWithInitialStateReentersAndBroadcastsFullState()
    {
        ServerChannel channel = new(0, new ChannelInfo("main"));
        PlayerLocation location = new("map", AreaMode.Normal, "room");
        ServerPlayer sender = CreatePlayer(channel, 1, location, CreatePlayerState(default), out Channel<EnvelopedPacket> senderQueue);
        ServerPlayer recipient = CreatePlayer(channel, 2, location, CreatePlayerState(default), out Channel<EnvelopedPacket> recipientQueue);
        PlayerState initialState = CreatePlayerState(new(10, 20));

        CreateDispatcher().DispatchPacket(
            sender,
            default,
            new PacketPlayerLocationChanged(1, location, initialState)
        );

        Assert.IsTrue(senderQueue.Reader.TryRead(out EnvelopedPacket responseEnvelope));
        PacketPlayerLocationChangedResponse response = (PacketPlayerLocationChangedResponse)responseEnvelope.Packet;
        Assert.AreEqual(recipient.ID, response.Players.Single().PlayerID);
        Assert.IsTrue(recipientQueue.Reader.TryRead(out EnvelopedPacket notificationEnvelope));
        PacketPlayerLocationChangedNotification notification = (PacketPlayerLocationChangedNotification)notificationEnvelope.Packet;
        Assert.IsNotNull(notification.InitialState);
        initialState.Position = new(90, 90);
        Assert.AreEqual(new Vector2(10, 20), notification.InitialState.Position);
    }

    [TestMethod]
    public void MapEntrySeparatesGeneralAndStateNotificationsAndClonesSnapshot()
    {
        ServerChannel channel = new(0, new ChannelInfo("main"));
        PlayerLocation oldLocation = new("old-map", AreaMode.Normal, "room");
        PlayerLocation newLocation = new("target-map", AreaMode.Normal, "room");
        ServerPlayer sender = CreatePlayer(channel, 1, oldLocation, CreatePlayerState(default), out Channel<EnvelopedPacket> senderQueue);
        ServerPlayer oldMapPlayer = CreatePlayer(channel, 2, oldLocation, CreatePlayerState(default), out Channel<EnvelopedPacket> oldMapQueue);
        PlayerState targetState = CreatePlayerState(new(20, 30));
        ServerPlayer targetMapPlayer = CreatePlayer(channel, 3, newLocation, targetState, out Channel<EnvelopedPacket> targetMapQueue);
        PlayerState initialState = CreatePlayerState(new(100, 200));

        CreateDispatcher().DispatchPacket(
            sender,
            default,
            new PacketPlayerLocationChanged(1, newLocation, initialState)
        );

        Assert.AreEqual(newLocation, sender.Location);
        Assert.AreSame(initialState, sender.State);
        Assert.DoesNotContain(sender, channel.Maps[oldLocation.Map].Players);
        Assert.Contains(sender, channel.Maps[newLocation.Map].Players);
        Assert.IsTrue(senderQueue.Reader.TryRead(out EnvelopedPacket responseEnvelope));
        PacketPlayerLocationChangedResponse response = (PacketPlayerLocationChangedResponse)responseEnvelope.Packet;
        PlayerMovedInitialDataWithID targetSnapshot = response.Players.Single();
        Assert.AreEqual(targetMapPlayer.ID, targetSnapshot.PlayerID);
        Assert.AreEqual(targetState.Position, targetSnapshot.InitialData.InitialState.Position);
        targetState.Position = new(999, 999);
        Assert.AreEqual(new Vector2(20, 30), targetSnapshot.InitialData.InitialState.Position);

        Assert.IsTrue(oldMapQueue.Reader.TryRead(out EnvelopedPacket generalEnvelope));
        PacketPlayerLocationChangedNotification generalNotification = (PacketPlayerLocationChangedNotification)generalEnvelope.Packet;
        Assert.IsNull(generalNotification.InitialState);
        Assert.IsTrue(targetMapQueue.Reader.TryRead(out EnvelopedPacket stateEnvelope));
        PacketPlayerLocationChangedNotification stateNotification = (PacketPlayerLocationChangedNotification)stateEnvelope.Packet;
        Assert.IsNotNull(stateNotification.InitialState);
        initialState.Position = new(999, 999);
        Assert.AreEqual(new Vector2(100, 200), stateNotification.InitialState.Position);
        Assert.IsTrue(stateEnvelope.Envelope.HasSender);
        Assert.AreEqual(sender.ID, stateEnvelope.Envelope.SenderPlayerID);
    }

    [TestMethod]
    public void FirstDebugObserverReceivesEmptySnapshotBeforeNextMapEntry()
    {
        ServerChannel channel = new(0, new ChannelInfo("main"));
        PlayerLocation origin = new("origin", AreaMode.Normal, "room");
        PlayerLocation debug = new("empty", AreaMode.Normal, string.Empty);
        ServerPlayer viewer = CreatePlayer(channel, 1, origin, CreatePlayerState(default), out var queue);
        ServerPlayer peer = CreatePlayer(channel, 2, origin, CreatePlayerState(default), out _);
        var dispatcher = CreateDispatcher();

        dispatcher.DispatchPacket(viewer, default, new PacketPlayerLocationChanged(127, debug, null));
        dispatcher.DispatchPacket(viewer, default, new PacketPlayerLocationChanged(130, origin, CreatePlayerState(default)));

        Assert.IsTrue(queue.Reader.TryRead(out var first));
        Assert.AreEqual(127, ((PacketPlayerLocationChangedResponse)first.Packet).MapEpoch);
        Assert.IsEmpty(((PacketPlayerLocationChangedResponse)first.Packet).Players);
        Assert.IsTrue(queue.Reader.TryRead(out var second));
        Assert.AreEqual(130, ((PacketPlayerLocationChangedResponse)second.Packet).MapEpoch);
        Assert.AreEqual(peer.ID, ((PacketPlayerLocationChangedResponse)second.Packet).Players.Single().PlayerID);
        Assert.IsFalse(queue.Reader.TryRead(out _));
    }

    [TestMethod]
    public void DebugMapReceivesSnapshotAndLeavingMapClearsStateAndMembership()
    {
        ServerChannel channel = new(0, new ChannelInfo("main"));
        PlayerLocation mapLocation = new("map", AreaMode.Normal, "room");
        PlayerLocation debugLocation = new("map", AreaMode.Normal, string.Empty);
        PlayerState otherState = CreatePlayerState(new(50, 60));
        ServerPlayer sender = CreatePlayer(channel, 1, mapLocation, CreatePlayerState(default), out Channel<EnvelopedPacket> senderQueue);
        ServerPlayer other = CreatePlayer(channel, 2, mapLocation, otherState, out Channel<EnvelopedPacket> otherQueue);
        ServerPacketDispatcher dispatcher = CreateDispatcher();

        dispatcher.DispatchPacket(sender, default, new PacketPlayerLocationChanged(1, debugLocation, null));

        Assert.IsNull(sender.State);
        Assert.AreEqual(debugLocation, sender.Location);
        Assert.Contains(sender, channel.Maps[mapLocation.Map].Players);
        Assert.IsTrue(senderQueue.Reader.TryRead(out EnvelopedPacket snapshotEnvelope));
        PacketPlayerLocationChangedResponse snapshot = (PacketPlayerLocationChangedResponse)snapshotEnvelope.Packet;
        Assert.AreEqual(other.ID, snapshot.Players.Single().PlayerID);

        dispatcher.DispatchPacket(sender, default, new PacketPlayerLocationChanged(1, PlayerLocation.Empty, null));

        Assert.IsNull(sender.State);
        Assert.AreEqual(PlayerLocation.Empty, sender.Location);
        Assert.DoesNotContain(sender, channel.Maps[mapLocation.Map].Players);
        Assert.IsTrue(otherQueue.Reader.TryRead(out _));
        Assert.IsTrue(otherQueue.Reader.TryRead(out _));
    }

    [TestMethod]
    public async Task DebugMapMigrationWaitsForSourceMapWriteLock()
    {
        ServerChannel channel = new(0, new ChannelInfo("main"));
        PlayerLocation debugLocation = new("map", AreaMode.Normal, string.Empty);
        ServerPlayer sender = CreatePlayer(channel, 1, debugLocation, null, out _);
        ReaderWriterLockSlim sourceMapLock = channel.Maps[debugLocation.Map].StateLock;
        ServerPacketDispatcher dispatcher = CreateDispatcher();

        using ManualResetEventSlim locked = new();
        using ManualResetEventSlim release = new();
        Thread lockThread = new(() =>
        {
            sourceMapLock.EnterWriteLock();
            try
            {
                locked.Set();
                release.Wait();
            }
            finally
            {
                sourceMapLock.ExitWriteLock();
            }
        });
        lockThread.Start();
        Assert.IsTrue(locked.Wait(TimeSpan.FromSeconds(2)));
        Task dispatch = Task.Run(() => dispatcher.DispatchPacket(
            sender, default, new PacketPlayerLocationChanged(1, PlayerLocation.Empty, null)
        ));
        try
        {
            Assert.IsTrue(SpinWait.SpinUntil(() => sourceMapLock.WaitingWriteCount > 0, TimeSpan.FromSeconds(2)));
            Assert.IsFalse(dispatch.IsCompleted);
            Assert.AreEqual(debugLocation, sender.Location);
        }
        finally
        {
            release.Set();
            Assert.IsTrue(lockThread.Join(TimeSpan.FromSeconds(2)));
        }

        await dispatch.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.AreEqual(PlayerLocation.Empty, sender.Location);
        Assert.IsFalse(channel.Maps.ContainsKey(debugLocation.Map));
    }

    [TestMethod]
    public void EnteringMapWithoutValidInitialStateDisconnects()
    {
        ServerChannel channel = new(0, new ChannelInfo("main"));
        ServerPlayer sender = CreatePlayer(channel, 1, PlayerLocation.Empty, null, out _);
        PlayerLocation target = new("map", AreaMode.Normal, "room");

        CreateDispatcher().DispatchPacket(sender, default, new PacketPlayerLocationChanged(1, target, null));

        Assert.IsFalse(sender.Endpoint.TryQueuePacket(new PacketPing()));
        Assert.AreEqual(PlayerLocation.Empty, sender.Location);
    }

    [TestMethod]
    public void EnteringMapWithTooManyFollowersDisconnectsWithoutChangingLocation()
    {
        ServerChannel channel = new(0, new ChannelInfo("main"));
        ServerPlayer sender = CreatePlayer(channel, 1, PlayerLocation.Empty, null, out _);
        PlayerState invalidState = CreatePlayerState(default);
        invalidState.FollowerInfos = new FollowerInfo[PlayerPacketValidator.MaxFollowersCount + 1];
        PlayerLocation target = new("map", AreaMode.Normal, "room");

        CreateDispatcher().DispatchPacket(sender, default, new PacketPlayerLocationChanged(1, target, invalidState));

        Assert.IsFalse(sender.Endpoint.TryQueuePacket(new PacketPing()));
        Assert.AreEqual(PlayerLocation.Empty, sender.Location);
    }

    private static ServerPacketDispatcher CreateDispatcher()
    {
        ServerPacketHandlerRegister register = new();
        new ServerPlayerLocationPacketHandler(NullLogger<ServerPlayerLocationPacketHandler>.Instance, new(), new()).Register(register);
        return new(register);
    }

    private static ServerPlayer CreatePlayer(
        ServerChannel channel,
        int id,
        PlayerLocation location,
        PlayerState? state,
        out Channel<EnvelopedPacket> queue
    )
    {
        ServerPlayer player = ServerTestSession.CreatePlayer(channel, id, out queue);
        player.Location = location;
        player.State = state;
        using (new ServerMapWriteLockScope(channel.GetMap(location.Map)))
        {
            channel.OnAddPlayer(player);
        }
        return player;
    }

    private static PlayerState CreatePlayerState(Vector2 position)
        => new()
        {
            Position = position,
            Animation = string.Empty,
            AnimationFrame = 0,
            Scale = Vector2.One,
            StateFlags = PlayerStateFlags.None,
            Dashes = 0,
            DeltaTime = 0,
            PlayerSpriteMode = default,
            HoldableInfo = default,
            FollowerInfos = [],
            WindDirection = Vector2.Zero
        };
}
