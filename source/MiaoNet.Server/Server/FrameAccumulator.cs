using MiaoNet.Shared;
using FrameFlags = MiaoNet.Shared.PlayerStateDelta.FrameFlags;

namespace MiaoNet.Server;

internal sealed class FrameAccumulator
{
    private PlayerStateDelta? latest;
    private FrameFlags changes;
    private FollowerInfoDelta[]? followerDeltas;

    public Lock Sync { get; } = new();
    public bool Pending => latest is not null;
    public long WindowRevision { get; private set; }

    public void Add(PlayerStateDelta delta)
    {
        latest = delta;
        changes |= delta.Flags & (FrameFlags.DashesChange | FrameFlags.HasWindDirection | FrameFlags.HasFollowerInitials);
        if (delta.HasFollowerDeltas)
            followerDeltas = delta.FollowerDeltas;
    }

    public PlayerStateDelta Sample(PlayerState state)
    {
        var last = latest!;
        var flags = last.Flags | changes;
        if (flags.HasFlag(FrameFlags.HasFollowerInitials))
            flags &= ~FrameFlags.HasFollowerDeltas;
        else if (followerDeltas is not null)
            flags |= FrameFlags.HasFollowerDeltas;

        if (flags == last.Flags && (!last.HasHoldable || last.HoldableInfo.Offset == state.HoldableInfo.Offset))
            return last;

        // The live follower array is mutated in place, but a queued packet can outlive this window.
        return new PlayerStateDelta(last.Position, last.Animation, last.AnimationFrame, last.Scale, flags, last.StateFlags)
        {
            Dashes = state.Dashes,
            DashDirection = last.DashDirection,
            WindDirection = state.WindDirection,
            HoldableInfo = state.HoldableInfo,
            DetachedHoldables = last.DetachedHoldables,
            FollowerInitials = flags.HasFlag(FrameFlags.HasFollowerInitials) ? (FollowerInfo[])state.FollowerInfos.Clone() : null,
            FollowerDeltas = flags.HasFlag(FrameFlags.HasFollowerDeltas) ? followerDeltas : null
        };
    }

    public void EndWindow(long revision)
    {
        WindowRevision = revision;
        latest = null;
        changes = FrameFlags.None;
        followerDeltas = null;
    }
}
