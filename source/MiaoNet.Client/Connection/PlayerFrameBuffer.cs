using MiaoNet.Shared;

namespace Celeste.Mod.MiaoNet;

/// <summary>
/// Buffers remote player frames between packet handling and the per-frame consumption in
/// <see cref="MiaoNetContext.Update"/>. The backlog threshold keeps a lagging queue from
/// growing without bound: once it exceeds the threshold, every queued frame is consumed
/// in one update to catch up.
/// </summary>
internal sealed class PlayerFrameBuffer
{
    private const int FrameQueueBacklogThreshold = 6;

    private readonly Dictionary<int, Queue<PlayerStateDelta>> frameQueues = new();

    public event Action<OnlinePlayer, PlayerStateDelta>? FrameTick;

    public void Enqueue(int playerID, PlayerStateDelta delta)
        => GetFrameQueue(playerID).Enqueue(delta);

    public void Remove(int playerID)
        => frameQueues.Remove(playerID);

    public void Clear()
        => frameQueues.Clear();

    public void Consume(ClientState state)
    {
        if (frameQueues.Count == 0)
            return;

        foreach (var pair in frameQueues)
        {
            var queue = pair.Value;
            if (queue.Count == 0)
                continue;

            if (!state.TryGetPlayer(pair.Key, out OnlinePlayer? player))
                continue;

            int consumeCount = queue.Count > FrameQueueBacklogThreshold ? queue.Count : 1;
            if (consumeCount > 1)
            {
                Logger.Debug(
                    LT.MiaoNetSync,
                    $"Frame queue backlog for {player.Info}: {queue.Count} frames queued, consuming {consumeCount} this frame to catch up."
                );
            }
            for (int i = 0; i < consumeCount && queue.TryDequeue(out PlayerStateDelta? delta); i++)
                FrameTick?.Invoke(player, delta!);
        }
    }

    private Queue<PlayerStateDelta> GetFrameQueue(int playerID)
    {
        if (!frameQueues.TryGetValue(playerID, out Queue<PlayerStateDelta>? queue))
        {
            queue = new();
            frameQueues[playerID] = queue;
        }
        return queue;
    }
}
