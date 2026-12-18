using MiaoNet.Shared;

namespace Celeste.Mod.MiaoNet;

internal readonly struct InterpolatedFrame
{
    private readonly float progress;
    private readonly FollowerInfoDelta[]? followers;

    public Vector2 Position { get; }
    public bool InterpolatePlayer { get; }
    public DetachedHoldableInfo[] DetachedHoldables { get; }

    public InterpolatedFrame(Vector2 start, PlayerStateDelta next, float progress, bool interpolatePlayer)
    {
        this.progress = progress;
        InterpolatePlayer = interpolatePlayer;
        DetachedHoldables = next.DetachedHoldables;
        Position = Lerp(start, next.Position, progress).Round();
        // A new follower list has no index correspondence with the current one.
        followers = next.HasFollowerDeltas ? next.FollowerDeltas : null;
    }

    public Vector2 GetFollowerOffset(int index, Vector2 start)
        => followers is null ? start : Lerp(start, followers[index].Offset, progress).Round();

    public Vector2 GetDetachedPosition(Vector2 start, Vector2 end)
        => PlayerFrameBuffer.CanInterpolate(start, end) ? Lerp(start, end, progress).Round() : start;

    private static Vector2 Lerp(Vector2 start, Vector2 end, float t)
        => new(float.Lerp(start.X, end.X, t), float.Lerp(start.Y, end.Y, t));
}

/// <summary>
/// Plays complete deltas in order and samples player and follower positions between them.
/// </summary>
internal sealed class PlayerFrameBuffer
{
    // Shared by sender and playback for interpolation testing.
    internal const float FrameInterval = 1f / 60f;
    // Allow one interpolation target and one early arrival without speeding up.
    private const int TargetFrames = 2;
    private const float CatchUpWindow = 0.2f;
    private const float MaxPlaybackRate = 2f;
    private const float FastForwardThreshold = 0.5f;
    private const float MinTeleportDistance = 32f;
    private const float MaxMovementPerFrame = 800f * FrameInterval;
    private const float MaxInterpolationDistance = MaxMovementPerFrame > MinTeleportDistance ? MaxMovementPerFrame : MinTeleportDistance;

    private sealed class Playback
    {
        public readonly Queue<PlayerStateDelta> Pending = new();
        public Vector2? Start;
        public float Elapsed;
    }

    private readonly Dictionary<int, Playback> frameQueues = new();

    public event Action<OnlinePlayer, PlayerStateDelta>? FrameTick;
    public event Action<OnlinePlayer, InterpolatedFrame>? InterpolatedFrameTick;

    public void Enqueue(int playerID, PlayerStateDelta delta)
    {
        if (!frameQueues.TryGetValue(playerID, out Playback? playback))
            frameQueues[playerID] = playback = new();
        playback.Pending.Enqueue(delta);
    }

    public void Remove(int playerID)
        => frameQueues.Remove(playerID);

    public void Clear()
        => frameQueues.Clear();

    public void Consume(ClientState state, float deltaTime, bool interpolate = true)
    {
        foreach (var (id, playback) in frameQueues)
        {
            var queue = playback.Pending;
            if (queue.Count == 0 || !state.TryGetPlayer(id, out OnlinePlayer? player))
                continue;

            bool starting = playback.Start is null;
            if (starting)
                PlayNext(player, playback);

            float excess = (queue.Count - TargetFrames) * FrameInterval - playback.Elapsed;
            if (excess > FastForwardThreshold)
            {
                Logger.Debug(LT.MiaoNetSync, $"Frame backlog for {player.Info}: advancing {queue.Count - TargetFrames} frames.");
                while (queue.Count > TargetFrames)
                    PlayNext(player, playback);
                playback.Elapsed = 0f;
                continue;
            }

            if (starting)
                continue;

            float rate = Math.Clamp(1f + excess / CatchUpWindow, 1f, MaxPlaybackRate);
            playback.Elapsed += deltaTime * rate;
            while (playback.Elapsed >= FrameInterval && queue.Count > 0)
            {
                playback.Elapsed -= FrameInterval;
                PlayNext(player, playback);
            }

            if (!queue.TryPeek(out var next))
            {
                playback.Elapsed = 0f;
                continue;
            }

            if (interpolate && playback.Elapsed > 0f && playback.Start is Vector2 start)
            {
                bool interpolatePlayer = CanInterpolate(start, next.Position);
                if (interpolatePlayer || next.DetachedHoldables.Length > 0)
                    InterpolatedFrameTick?.Invoke(player, new(start, next, playback.Elapsed / FrameInterval, interpolatePlayer));
            }
        }
    }

    internal static bool CanInterpolate(Vector2 start, Vector2 end)
    {
        float dx = end.X - start.X;
        float dy = end.Y - start.Y;
        return dx * dx + dy * dy <= MaxInterpolationDistance * MaxInterpolationDistance;
    }

    private void PlayNext(OnlinePlayer player, Playback playback)
    {
        var delta = playback.Pending.Dequeue();
        playback.Start = delta.Position;
        FrameTick?.Invoke(player, delta);
    }
}
