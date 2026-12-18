using MiaoNet.Shared;

namespace MiaoNet.UnitTest;

[TestClass]
public sealed class PlayerStateDeltaApplicationTests
{
    [TestMethod]
    public void FollowerDeltaLengthMismatchDoesNotPartiallyApplyTheFrame()
    {
        PlayerState state = CreateState(
            new FollowerInfo(FollowerType.Strawberry, "sprite", "old-animation", 2, default)
        );
        PlayerStateDelta delta = CreateDelta(
            new(10, 20),
            PlayerStateDelta.FrameFlags.HasFollowerDeltas,
            PlayerStateFlags.None
        );
        delta.FollowerDeltas = [];

        Assert.ThrowsExactly<ArgumentException>(() => state.ApplyDelta(delta));

        Assert.AreEqual(Vector2.Zero, state.Position);
        Assert.AreEqual("old-animation", state.FollowerInfos[0].AnimationID.Value);
    }

    [TestMethod]
    public void FrameDeltaUpdatesDashDirectionWithClientEncoding()
    {
        PlayerState state = CreateState();
        PlayerStateDelta delta = CreateDelta(
            new(10, 20),
            PlayerStateDelta.FrameFlags.None,
            PlayerStateFlags.Dashing
        );
        delta.DashDirection = 64;

        state.ApplyDelta(delta);

        Assert.AreEqual(64 / (float)byte.MaxValue * MathF.Tau, state.LastDashDirection, 0.0001f);
    }

    private static PlayerStateDelta CreateDelta(
        Vector2 position,
        PlayerStateDelta.FrameFlags flags,
        PlayerStateFlags stateFlags
    ) => new(position, "run", 1, Vector2.One, flags, stateFlags);

    private static PlayerState CreateState(params FollowerInfo[] followers)
        => new()
        {
            Position = Vector2.Zero,
            Animation = string.Empty,
            AnimationFrame = 0,
            Scale = Vector2.One,
            StateFlags = PlayerStateFlags.None,
            Dashes = 0,
            DeltaTime = 0,
            PlayerSpriteMode = default,
            HoldableInfo = default,
            FollowerInfos = followers,
            WindDirection = Vector2.Zero
        };
}
