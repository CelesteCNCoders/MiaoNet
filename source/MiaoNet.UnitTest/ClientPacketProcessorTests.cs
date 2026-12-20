using Celeste.Mod.MiaoNet;
using MiaoNet.Shared;

namespace MiaoNet.UnitTest;

[TestClass]
public sealed class ClientPacketProcessorTests
{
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
        ), new AvatarConfig(showAvatar: false, shape: AvatarShape.Rectangle));
        state.OnPlayerLocationChanged(new("map", AreaMode.Normal, "room"));
        OnlinePlayer remote = state.OnNewPlayerJoined(channelID, 2, new(2, "remote", "", "", Color.White), PlayerGlobalFlags.None);
        remote.Location = state.Self.Location;
        remote.State = CreatePlayerState();
        PlayerFrameBuffer buffer = new();
        return (state, remote, buffer, new ClientPacketProcessor(buffer, new ClientRequestHandler()));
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
