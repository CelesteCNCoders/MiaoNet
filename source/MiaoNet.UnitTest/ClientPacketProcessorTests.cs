using Celeste.Mod.MiaoNet;
using MiaoNet.Shared;

namespace MiaoNet.UnitTest;

[TestClass]
public sealed class ClientPacketProcessorTests
{
    [TestMethod]
    public void ReturningToSameMapWaitsForLatestSnapshotButKeepsPresenceUpdates()
    {
        var (state, remote, _, processor) = CreateClient();
        var envelope = PacketEnvelope.FromSender(remote.ID);
        var origin = state.Self.Location;
        PlayerLocation other = new("other", AreaMode.Normal, "room");
        state.OnPlayerLocationChanged(other);
        int stale = state.LocalMapEpoch;
        state.OnPlayerLocationChanged(origin);
        int snapshots = 0, interactions = 0;
        processor.PlayerLocationChangeResponded += _ => snapshots++;
        processor.PlayerGrabJumpOut += _ => interactions++;
        processor.Dispatch(state, new(default, new PacketPlayerLocationChangedResponse(stale, [new(remote.ID, new(CreatePlayerState()))])));
        processor.Dispatch(state, new(envelope, new PacketPlayerLocationChangedNotification(other, CreatePlayerState())));
        processor.Dispatch(state, new(default, new PacketPlayerGrabJumpOut(remote.ID)));
        Assert.AreEqual(other, remote.Location);
        Assert.IsNull(remote.State);
        Assert.AreEqual(0, snapshots);
        Assert.AreEqual(0, interactions);

        processor.Dispatch(state, new(envelope, new PacketPlayerLocationChangedNotification(origin, null)));
        var current = CreatePlayerState();
        processor.Dispatch(state, new(default, new PacketPlayerLocationChangedResponse(state.LocalMapEpoch, [new(remote.ID, new(current))])));
        processor.Dispatch(state, new(default, new PacketPlayerGrabJumpOut(remote.ID)));
        Assert.AreSame(current, remote.State);
        Assert.AreEqual(1, snapshots);
        Assert.AreEqual(1, interactions);
    }

    [TestMethod]
    public void ForcedReloadAndExitInvalidateSnapshotsButRoomChangeDoesNot()
    {
        var (state, remote, _, processor) = CreateClient();
        state.OnPlayerLocationChanged(new("map", AreaMode.Normal, "next"));
        Assert.IsTrue(state.IsMapSynchronized);
        state.OnPlayerLocationChanged(state.Self.Location, forceFullChange: true);
        Assert.IsFalse(state.IsMapSynchronized);
        Assert.IsNull(remote.State);
        int pending = state.LocalMapEpoch;
        state.OnPlayerLocationChanged(PlayerLocation.Empty);
        processor.Dispatch(state, new(default, new PacketPlayerLocationChangedResponse(pending, [new(remote.ID, new(CreatePlayerState()))])));
        Assert.IsFalse(state.IsMapSynchronized);
        Assert.IsNull(remote.State);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ChannelMovePublishesMembershipWithOnlySynchronizedMapState(bool synchronized)
    {
        var (state, remote, _, processor) = CreateClient();
        var channel = state.OnNewChannelCreated(42, new ChannelInfo("next"));
        processor.Dispatch(state, new(PacketEnvelope.FromSender(remote.ID),
            new PacketPlayerChannelMovedNotification(channel.ID, null, null)));
        if (!synchronized)
            state.OnPlayerLocationChanged(PlayerLocation.Empty);

        var snapshot = CreatePlayerState();
        bool notified = false;
        processor.SelfChannelMoved += () =>
        {
            Assert.AreSame(channel, state.SelfChannel);
            Assert.AreSame(remote, state.SelfChannel.Players.Single());
            Assert.AreSame(synchronized ? snapshot : null, remote.State);
            notified = true;
        };
        processor.Dispatch(state, new(default, new PacketPlayerChannelMovedResponse(
            channel.ID, [new(remote.ID, new(snapshot))], null)));
        Assert.IsTrue(notified);
    }

    [TestMethod]
    public void RoomChangePreservesPendingFollowerFramesInOrder()
    {
        var (state, remote, buffer, processor) = CreateClient();
        var envelope = PacketEnvelope.FromSender(remote.ID);
        var baseline = remote.State;
        PlayerState ghostState = CreatePlayerState();
        buffer.FrameTick += (_, delta) => ghostState.ApplyDelta(delta);
        PlayerStateDelta initials = CreateDelta(PlayerStateDelta.FrameFlags.HasFollowerInitials);
        initials.FollowerInitials = [new(FollowerType.Strawberry, "berry", "idle", 0, default)];
        PlayerStateDelta update = CreateDelta(PlayerStateDelta.FrameFlags.HasFollowerDeltas);
        update.FollowerDeltas = [new("moving", 1, default)];
        PlayerLocation room = new("map", AreaMode.Normal, "next-room");

        processor.Dispatch(state, new(envelope, new PacketPlayerFrame(initials)));
        processor.Dispatch(state, new(envelope, new PacketPlayerLocationChangedNotification(room, null)));
        processor.Dispatch(state, new(envelope, new PacketPlayerFrame(update)));

        Assert.AreEqual(room, remote.Location);
        Assert.AreSame(baseline, remote.State);
        Assert.AreEqual("moving", remote.State!.FollowerInfos[0].AnimationID.Value);
        buffer.Consume(state);
        Assert.AreEqual("idle", ghostState.FollowerInfos[0].AnimationID.Value);
        buffer.Consume(state);
        Assert.AreEqual("moving", ghostState.FollowerInfos[0].AnimationID.Value);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void LeavingMapOrReplacingBaselineClearsPendingFrames(bool replaceBaseline)
    {
        var (state, remote, buffer, processor) = CreateClient();
        var envelope = PacketEnvelope.FromSender(remote.ID);
        List<PlayerStateDelta> played = new();
        buffer.FrameTick += (_, delta) => played.Add(delta);
        var nextState = replaceBaseline ? CreatePlayerState() : null;
        var location = replaceBaseline ? remote.Location : PlayerLocation.Empty;

        processor.Dispatch(state, new(envelope, new PacketPlayerFrame(CreateDelta(PlayerStateDelta.FrameFlags.None))));
        processor.Dispatch(state, new(envelope, new PacketPlayerLocationChangedNotification(location, nextState)));
        buffer.Consume(state);

        Assert.AreSame(nextState, remote.State);
        Assert.IsEmpty(played);
    }

    private static (ClientState, OnlinePlayer, PlayerFrameBuffer, ClientPacketProcessor) CreateClient()
    {
        int channelID = ChannelInfo.MainChannelID;
        ClientState state = new(new PacketClientInitial(
            channelID, 1, new(1, "self", "", "", Color.White),
            [new(channelID, new ChannelInfo("main"))], [], [], new("", ""), ""
        ), showAvatar: false);
        state.OnPlayerLocationChanged(new("map", AreaMode.Normal, "room"));
        OnlinePlayer remote = state.OnNewPlayerJoined(channelID, 2, new(2, "remote", "", "", Color.White), PlayerGlobalFlags.None);
        remote.Location = state.Self.Location;
        PlayerFrameBuffer buffer = new();
        ClientPacketProcessor processor = new(buffer, new ClientRequestHandler());
        processor.Dispatch(state, new(default, new PacketPlayerLocationChangedResponse(
            state.LocalMapEpoch, [new(remote.ID, new(CreatePlayerState()))])));
        return (state, remote, buffer, processor);
    }

    private static PlayerStateDelta CreateDelta(PlayerStateDelta.FrameFlags flags)
        => new(Vector2.Zero, "idle", 0, Vector2.One, flags, PlayerStateFlags.None);

    private static PlayerState CreatePlayerState() => new()
    {
        Position = Vector2.Zero,
        Animation = "idle",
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
