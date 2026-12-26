using Celeste.Mod.MiaoNet;
using MiaoNet.Shared;

namespace MiaoNet.UnitTest;

[TestClass]
public sealed class ClientPacketProcessorTests
{
    [TestMethod]
    public void ReleasedItemsSurviveFrameAndSnapshotRoundTripsUntilPickup()
    {
        var delta = CreateDelta(PlayerStateDelta.FrameFlags.HasDetachedHoldables);
        delta.DetachedHoldables = [
            new(1, HoldableType.Theo, new(3, 5), 255),
            new(134, HoldableType.Jelly, new(8, 7), 123, "fall", 2, Vector2.One, 0.2f)
        ];
        ByteArrayBufferWriter buffer = new();
        var writer = new RefBinaryWriter(buffer);
        delta.Serialize(ref writer, new([]));
        writer.Flush();
        var reader = new RefBinaryReader(buffer.WrittenSpan);
        var state = CreatePlayerState();
        state.HoldableInfo = new(HoldableType.Theo, Vector2.Zero);
        state.ApplyDelta(PlayerStateDelta.Deserialize(ref reader, new([])));
        Assert.AreEqual(HoldableType.None, state.HoldableInfo.Type);

        buffer = new();
        writer = new(buffer);
        state.Clone().Serialize(ref writer, new([]));
        writer.Flush();
        reader = new(buffer.WrittenSpan);
        var snapshot = PlayerState.Deserialize(ref reader, new([]));
        Assert.HasCount(2, snapshot.DetachedHoldables);
        Assert.AreEqual(new Vector2(3, 5), snapshot.DetachedHoldables[0].Position);
        var jelly = snapshot.DetachedHoldables[1];
        Assert.AreEqual(134, jelly.ID);
        Assert.AreEqual("fall", jelly.Animation.Value);
        Assert.AreEqual((byte)123, jelly.Opacity);
        Assert.AreEqual(0.2f, jelly.Rotation);

        var pickup = CreateDelta(PlayerStateDelta.FrameFlags.HasHoldable);
        pickup.HoldableInfo = new(HoldableType.Theo, Vector2.Zero);
        snapshot.ApplyDelta(pickup);
        Assert.IsEmpty(snapshot.DetachedHoldables);
        Assert.AreEqual(HoldableType.Theo, snapshot.HoldableInfo.Type);
    }

    [TestMethod]
    public void SampledFrameUpdatesStateImmediatelyAndInterpolatesOverItsOwnDuration()
    {
        var (state, remote, buffer, processor) = CreateClient();
        var sender = PacketEnvelope.FromSender(remote.ID);
        var samples = new List<Vector2>();
        var played = new List<Vector2>();
        buffer.InterpolatedFrameTick += (_, frame) => samples.Add(frame.Position);
        buffer.FrameTick += (_, frame) => played.Add(frame.Position);
        processor.Dispatch(state, new(sender, new PacketPlayerFrame(CreateDelta(default))));
        buffer.Consume(state, 0);
        PlayerStateDelta next = new(new(60, 0), "run", 1, Vector2.One, default, default);
        processor.Dispatch(state, new(sender, new PacketSampledPlayerFrame(100, next)));
        Assert.AreEqual(next.Position, remote.State!.Position);
        buffer.Consume(state, 0.05f);
        CollectionAssert.AreEqual(new[] { new Vector2(30, 0) }, samples);
        CollectionAssert.AreEqual(new[] { Vector2.Zero }, played);
        buffer.Consume(state, 0.05f);
        CollectionAssert.AreEqual(new[] { Vector2.Zero, next.Position }, played);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void PromotionCompletesSampledPrefixWithoutSkippingFollowerChanges(bool explicitCatchUp)
    {
        var (state, remote, buffer, processor) = CreateClient();
        var sender = PacketEnvelope.FromSender(remote.ID);
        var ghost = CreatePlayerState();
        buffer.FrameTick += (_, frame) => ghost.ApplyDelta(frame);
        processor.Dispatch(state, new(sender, new PacketPlayerFrame(CreateDelta(default))));
        buffer.Consume(state, 0);
        var initial = CreateDelta(PlayerStateDelta.FrameFlags.HasFollowerInitials);
        initial.FollowerInitials = [new(FollowerType.Key, "key", "idle", 0, default)];
        processor.Dispatch(state, new(sender, new PacketSampledPlayerFrame(100, initial)));
        buffer.Consume(state, 0.02f);
        Assert.IsEmpty(ghost.FollowerInfos);
        var next = CreateDelta(PlayerStateDelta.FrameFlags.HasFollowerDeltas);
        next.FollowerDeltas = [new("move", 2, default)];
        if (explicitCatchUp)
            processor.Dispatch(state, new(sender, new PacketSampledPlayerFrame(0, next)));
        else
            processor.Dispatch(state, new(sender, new PacketPlayerFrame(next)));
        buffer.Consume(state, 0);
        Assert.AreEqual("key", ghost.FollowerInfos.Single().SpriteID.Value);
        Assert.AreEqual(explicitCatchUp ? "move" : "idle", ghost.FollowerInfos.Single().AnimationID.Value);
        buffer.Consume(state, state.FrameInterval);
        Assert.AreEqual("move", ghost.FollowerInfos.Single().AnimationID.Value);
    }

    [TestMethod]
    public void TickRateChangePreservesInterpolationProgress()
    {
        var (state, remote, buffer, processor) = CreateClient();
        buffer.Enqueue(remote.ID, CreateDelta(default));
        buffer.Enqueue(remote.ID, new(new(80, 0), "idle", 0, Vector2.One, default, default));
        buffer.Consume(state, 0f);
        buffer.Consume(state, state.FrameInterval / 4);
        var bytes = RefBinarySerialization.Serialize(new PacketTickRate(5));
        processor.Dispatch(state, new(default, RefBinarySerialization.Deserialize<PacketTickRate>(bytes)));
        List<Vector2> samples = new();
        buffer.InterpolatedFrameTick += (_, frame) => samples.Add(frame.Position);
        buffer.Consume(state, 0.05f);
        CollectionAssert.AreEqual(new[] { new Vector2(40, 0) }, samples);
    }

    [TestMethod]
    public void DetachedMovementContinuesAcrossPlayerTeleport()
    {
        var (state, remote, buffer, _) = CreateClient();
        var first = CreateDelta(PlayerStateDelta.FrameFlags.HasDetachedHoldables);
        first.DetachedHoldables = [new(1, HoldableType.Theo, new(10, 10), 255)];
        PlayerStateDelta next = new(new(400, 0), "idle", 0, Vector2.One, PlayerStateDelta.FrameFlags.HasDetachedHoldables, default);
        next.DetachedHoldables = [new(1, HoldableType.Theo, new(13, 8), 255)];
        List<Vector2> samples = new();
        buffer.InterpolatedFrameTick += (_, frame) =>
        {
            Assert.IsFalse(frame.InterpolatePlayer);
            samples.Add(frame.GetDetachedPosition(first.DetachedHoldables[0].Position, frame.DetachedHoldables[0].Position));
        };
        buffer.Enqueue(remote.ID, first);
        buffer.Enqueue(remote.ID, next);
        buffer.Consume(state, 0f);
        buffer.Consume(state, state.FrameInterval / 2);
        CollectionAssert.AreEqual(new[] { new Vector2(12, 9) }, samples);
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
        buffer.Consume(state, 0f);
        buffer.Consume(state, state.FrameInterval / 2);
        Assert.AreEqual("idle", ghostState.FollowerInfos[0].AnimationID.Value);
        buffer.Consume(state, state.FrameInterval / 2);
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
        buffer.Consume(state, state.FrameInterval);

        Assert.AreSame(nextState, remote.State);
        Assert.IsEmpty(played);
    }

    [TestMethod]
    public void PlaybackInterpolatesPositionAndStopsAtLastCompleteFrame()
    {
        var (state, remote, buffer, _) = CreateClient();
        List<PlayerStateDelta> played = new();
        List<Vector2> samples = new();
        buffer.FrameTick += (_, delta) => played.Add(delta);
        buffer.InterpolatedFrameTick += (_, frame) => samples.Add(frame.Position);
        PlayerStateDelta first = new(new(2, 4), "idle", 0, Vector2.One, default, default);
        PlayerStateDelta second = new(new(14, -8), "run", 1, Vector2.One, default, default);
        buffer.Enqueue(remote.ID, first);
        buffer.Consume(state, 0f);
        buffer.Consume(state, 1f);
        buffer.Enqueue(remote.ID, second);
        buffer.Consume(state, state.FrameInterval / 2);
        CollectionAssert.AreEqual(new[] { first }, played);
        CollectionAssert.AreEqual(new[] { new Vector2(8, -2) }, samples);

        buffer.Consume(state, state.FrameInterval / 2);
        buffer.Consume(state, 1f);
        CollectionAssert.AreEqual(new[] { first, second }, played);
        Assert.HasCount(1, samples);
    }

    [TestMethod]
    public void InterpolatedPlayerAndFollowerPositionsAreRounded()
    {
        var (state, remote, buffer, _) = CreateClient();
        List<InterpolatedFrame> samples = new();
        buffer.InterpolatedFrameTick += (_, frame) => samples.Add(frame);
        var first = CreateDelta(PlayerStateDelta.FrameFlags.HasFollowerInitials);
        first.FollowerInitials = [new(FollowerType.Strawberry, "berry", "idle", 0, default)];
        var next = new PlayerStateDelta(new(3, 3), "idle", 0, Vector2.One,
            PlayerStateDelta.FrameFlags.HasFollowerDeltas, default);
        next.FollowerDeltas = [new("idle", 0, new(3, 3))];

        buffer.Enqueue(remote.ID, first);
        buffer.Enqueue(remote.ID, next);
        buffer.Consume(state, 0f);
        buffer.Consume(state, state.FrameInterval / 2);

        Assert.HasCount(1, samples);
        Assert.AreEqual(new Vector2(2, 2), samples[0].Position);
        Assert.AreEqual(new Vector2(2, 2), samples[0].GetFollowerOffset(0, Vector2.Zero));
    }

    [TestMethod]
    public void DisablingInterpolationPreservesCompleteFrameTiming()
    {
        var (state, remote, buffer, _) = CreateClient();
        List<float> played = new();
        List<float> samples = new();
        buffer.FrameTick += (_, frame) => played.Add(frame.Position.X);
        buffer.InterpolatedFrameTick += (_, frame) => samples.Add(frame.Position.X);
        foreach (float x in new float[] { 0, 4, 8 })
            buffer.Enqueue(remote.ID, new(new(x, 0), "idle", 0, Vector2.One, default, default));

        buffer.Consume(state, 0f, interpolate: false);
        buffer.Consume(state, state.FrameInterval / 2, interpolate: false);
        CollectionAssert.AreEqual(new float[] { 0 }, played);
        Assert.IsEmpty(samples);
        buffer.Consume(state, state.FrameInterval / 2, interpolate: false);
        CollectionAssert.AreEqual(new float[] { 0, 4 }, played);
        buffer.Consume(state, state.FrameInterval / 2, interpolate: true);
        CollectionAssert.AreEqual(new float[] { 6 }, samples);
    }

    [TestMethod]
    public void BacklogAcceleratesPlaybackWithoutSkippingDeltas()
    {
        var (state, remote, buffer, _) = CreateClient();
        List<float> played = new();
        float position = 0;
        buffer.FrameTick += (_, frame) => played.Add(frame.Position.X);
        buffer.InterpolatedFrameTick += (_, frame) => position = frame.Position.X;
        for (int i = 0; i <= 3; i++)
            buffer.Enqueue(remote.ID, new(new(i * 32, 0), "idle", 0, Vector2.One, default, default));

        buffer.Consume(state, 0f);
        buffer.Consume(state, state.FrameInterval / 4);
        Assert.IsTrue(position > 8f && position <= 16f);
        buffer.Consume(state, 1f);
        CollectionAssert.AreEqual(new float[] { 0, 32, 64, 96 }, played);
    }

    [TestMethod]
    public void LargeBurstPreservesDeltasAndLeavesFramesForInterpolation()
    {
        var (state, remote, buffer, _) = CreateClient();
        List<float> played = new();
        List<float> samples = new();
        buffer.FrameTick += (_, frame) => played.Add(frame.Position.X);
        buffer.InterpolatedFrameTick += (_, frame) => samples.Add(frame.Position.X);
        var positions = Enumerable.Range(0, 64).Select(i => i * 2f).ToArray();
        foreach (float x in positions)
            buffer.Enqueue(remote.ID, new(new(x, 0), "idle", 0, Vector2.One, default, default));

        buffer.Consume(state, 0f);
        Assert.IsTrue(played.Count > 1 && played.Count < positions.Length);
        buffer.Consume(state, state.FrameInterval / 2);
        CollectionAssert.AreEqual(new[] { played[^1] + 1f }, samples);
        buffer.Consume(state, 1f);
        CollectionAssert.AreEqual(positions, played);
    }

    [TestMethod]
    public void TeleportSkipsOnlyTheJumpAndPreservesFrameTiming()
    {
        var (state, remote, buffer, _) = CreateClient();
        List<Vector2> played = new();
        List<Vector2> samples = new();
        buffer.FrameTick += (_, frame) => played.Add(frame.Position);
        buffer.InterpolatedFrameTick += (_, frame) => samples.Add(frame.Position);
        buffer.Enqueue(remote.ID, CreateDelta(default));
        buffer.Enqueue(remote.ID, new(new(200, -100), "idle", 0, Vector2.One, default, default));
        buffer.Enqueue(remote.ID, new(new(208, -96), "run", 0, Vector2.One, default, default));

        buffer.Consume(state, 0f);
        buffer.Consume(state, state.FrameInterval / 2);
        Assert.IsEmpty(samples);
        CollectionAssert.AreEqual(new[] { Vector2.Zero }, played);

        buffer.Consume(state, state.FrameInterval / 2);
        CollectionAssert.AreEqual(new[] { Vector2.Zero, new Vector2(200, -100) }, played);
        buffer.Consume(state, state.FrameInterval / 2);
        CollectionAssert.AreEqual(new[] { new Vector2(204, -98) }, samples);
    }

    [TestMethod]
    public void FollowersMoveWithPlayerAndKeepTheirOffsetsUntilReplacement()
    {
        var (state, remote, buffer, _) = CreateClient();
        var first = CreateDelta(PlayerStateDelta.FrameFlags.HasFollowerInitials);
        first.FollowerInitials = [new(FollowerType.Strawberry, "berry", "idle", 0, new(-4, 2))];
        PlayerStateDelta second = new(new(12, 8), "run", 1, Vector2.One, PlayerStateDelta.FrameFlags.HasFollowerDeltas, default);
        second.FollowerDeltas = [new("moving", 1, new(-8, 6))];
        var replacement = CreateDelta(PlayerStateDelta.FrameFlags.HasFollowerInitials);
        replacement.FollowerInitials = [];
        Vector2 offset = default;
        List<Vector2> samples = new();
        buffer.FrameTick += (_, frame) => offset = frame.HasFollowerInitials
            ? frame.FollowerInitials[0].Offset : frame.FollowerDeltas![0].Offset;
        buffer.InterpolatedFrameTick += (_, frame) => samples.Add(frame.GetFollowerOffset(0, offset));
        buffer.Enqueue(remote.ID, first);
        buffer.Enqueue(remote.ID, second);
        buffer.Enqueue(remote.ID, replacement);
        buffer.Consume(state, 0f);
        buffer.Consume(state, state.FrameInterval / 2);
        buffer.Consume(state, state.FrameInterval / 2);
        buffer.Consume(state, state.FrameInterval / 2);
        CollectionAssert.AreEqual(new[] { new Vector2(-6, 4), new Vector2(-8, 6) }, samples);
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
