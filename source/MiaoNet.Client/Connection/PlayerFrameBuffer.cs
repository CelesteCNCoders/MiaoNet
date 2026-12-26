using MiaoNet.Shared;

namespace Celeste.Mod.MiaoNet;

internal readonly struct InterpolatedFrame
{
    private readonly float progress;
    private readonly float maxDistance;
    private readonly FollowerInfoDelta[]? followers;

    public Vector2 Position { get; }
    public bool InterpolatePlayer { get; }
    public DetachedHoldableInfo[] DetachedHoldables { get; }

    public InterpolatedFrame(Vector2 start, PlayerStateDelta next, float progress, float maxDistance)
    {
        this.progress = progress;
        this.maxDistance = maxDistance;
        InterpolatePlayer = CanInterpolate(start, next.Position);
        DetachedHoldables = next.DetachedHoldables;
        Position = Lerp(start, next.Position, progress).Round();
        // A new follower list has no index correspondence with the current one.
        followers = next.HasFollowerDeltas ? next.FollowerDeltas : null;
    }

    public Vector2 GetFollowerOffset(int index, Vector2 start)
        => followers is null ? start : Lerp(start, followers[index].Offset, progress).Round();

    public Vector2 GetDetachedPosition(Vector2 start, Vector2 end)
        => CanInterpolate(start, end) ? Lerp(start, end, progress).Round() : start;

    private bool CanInterpolate(Vector2 start, Vector2 end)
    {
        float dx = end.X - start.X;
        float dy = end.Y - start.Y;
        return dx * dx + dy * dy <= maxDistance * maxDistance;
    }

    private static Vector2 Lerp(Vector2 start, Vector2 end, float t)
        => new(float.Lerp(start.X, end.X, t), float.Lerp(start.Y, end.Y, t));
}

/// <summary>
/// Plays complete deltas in order and samples player and follower positions between them.
/// </summary>
internal sealed class PlayerFrameBuffer
{
    private const float CatchUpWindow = 0.2f;
    private const float MaxPlaybackRate = 2f;
    private const float FastForwardThreshold = 0.5f;
    private const float MinTeleportDistance = 32f;
    private const float MaxSpeed = 800f;

    private readonly struct BufferedFrame
    {
        public readonly PlayerStateDelta Delta;
        public readonly ushort? Milliseconds;

        public BufferedFrame(PlayerStateDelta delta, ushort? milliseconds)
        {
            Delta = delta;
            Milliseconds = milliseconds;
        }

        public float Duration(float interval) => Milliseconds is ushort ms ? ms / 1000f : interval;
    }

    private sealed class Playback
    {
        public readonly Queue<BufferedFrame> Pending = new();
        public Vector2? Start;
        public float Progress;
        public int ImmediateCount;
        private int regularCount;
        private long sampledMilliseconds;
        private bool sampled;

        public float Duration(float interval) => regularCount * interval + sampledMilliseconds / 1000f;

        public void Enqueue(BufferedFrame frame)
        {
            if (frame.Milliseconds is ushort ms)
                sampledMilliseconds += ms;
            else
                regularCount++;

            // On promotion, finish the sampled prefix in order, including any structural deltas.
            if (sampled && frame.Milliseconds is null)
                ImmediateCount = Pending.Count;
            Pending.Enqueue(frame);
            if (frame.Milliseconds == 0)
                ImmediateCount = Pending.Count;
            sampled = frame.Milliseconds is > 0;
        }

        public PlayerStateDelta Dequeue()
        {
            var frame = Pending.Dequeue();
            if (frame.Milliseconds is ushort ms)
                sampledMilliseconds -= ms;
            else
                regularCount--;
            return frame.Delta;
        }
    }

    private readonly Dictionary<int, Playback> frameQueues = new();

    public event Action<OnlinePlayer, PlayerStateDelta>? FrameTick;
    public event Action<OnlinePlayer, InterpolatedFrame>? InterpolatedFrameTick;

    public void Enqueue(int playerID, PlayerStateDelta delta, ushort? playbackMilliseconds = null)
    {
        if (!frameQueues.TryGetValue(playerID, out Playback? playback))
            frameQueues[playerID] = playback = new();
        playback.Enqueue(new(delta, playbackMilliseconds));
    }

    public void Remove(int playerID)
        => frameQueues.Remove(playerID);

    public void Clear()
        => frameQueues.Clear();

    public void Consume(ClientState state, float deltaTime, bool interpolate = true)
    {
        float interval = state.FrameInterval;
        foreach (var (id, playback) in frameQueues)
        {
            var queue = playback.Pending;
            if (queue.Count == 0 || !state.TryGetPlayer(id, out OnlinePlayer? player))
                continue;

            if (playback.ImmediateCount > 0)
            {
                while (playback.ImmediateCount > 0)
                {
                    PlayNext(player, playback);
                    playback.ImmediateCount--;
                }
                playback.Progress = 0f;
            }

            bool starting = playback.Start is null;
            if (starting)
                PlayNext(player, playback);
            if (!queue.TryPeek(out var next))
                continue;

            float duration = next.Duration(interval);
            float budget = Math.Max(2f * interval, duration);
            float excess = playback.Duration(interval) - playback.Progress * duration - budget;
            if (excess > FastForwardThreshold)
            {
                Logger.Debug(LT.MiaoNetSync, $"Frame backlog for {player.Info}: advancing past {excess:F2}s of buffered frames.");
                while (queue.Count > 1 && playback.Duration(interval) > budget)
                    PlayNext(player, playback);
                playback.Progress = 0f;
                continue;
            }

            if (starting)
                continue;

            float rate = Math.Clamp(1f + excess / CatchUpWindow, 1f, MaxPlaybackRate);
            float elapsed = playback.Progress * duration + deltaTime * rate;
            while (elapsed >= duration)
            {
                elapsed -= duration;
                PlayNext(player, playback);
                if (!queue.TryPeek(out next))
                    break;
                duration = next.Duration(interval);
            }

            playback.Progress = queue.Count == 0 ? 0f : elapsed / duration;
            if (interpolate && playback.Progress > 0f && playback.Start is Vector2 start)
            {
                float maxDistance = Math.Max(MinTeleportDistance, MaxSpeed * duration);
                InterpolatedFrame sample = new(start, next.Delta, playback.Progress, maxDistance);
                if (sample.InterpolatePlayer || next.Delta.DetachedHoldables.Length > 0)
                    InterpolatedFrameTick?.Invoke(player, sample);
            }
        }
    }

    private void PlayNext(OnlinePlayer player, Playback playback)
    {
        var delta = playback.Dequeue();
        playback.Start = delta.Position;
        FrameTick?.Invoke(player, delta);
    }
}
