using MiaoNet.ClientShared;
using MiaoNet.Shared;

namespace Celeste.Mod.MiaoNet;

/// <summary>
/// Delivers request outcomes on the game main thread. Requests are started from the main
/// thread but answered on the network thread, so completions are collected here and run
/// from <see cref="Update"/> instead of on a pool thread.
/// </summary>
public sealed class MainThreadRequestAdapter
{
    private readonly List<TrackedRequest> tracked = [];

    public void Track<TResponse>(
        Task<RequestResult<TResponse>> task,
        Func<bool> stillRelevant,
        Action<RequestResult<TResponse>> onCompleted
    ) where TResponse : IPacketResponse
        => tracked.Add(new TrackedRequest<TResponse>(task, stillRelevant, onCompleted));

    /// <summary>Delivers ConnectionEnded to every outcome not yet delivered, on the calling main thread.</summary>
    public void Disconnect()
    {
        TrackedRequest[] requests = [.. tracked];
        tracked.Clear();

        List<Exception>? failures = null;
        foreach (TrackedRequest entry in requests)
        {
            try
            {
                entry.Disconnect();
            }
            catch (Exception e)
            {
                (failures ??= []).Add(e);
            }
        }

        if (failures is not null)
            throw new AggregateException(failures);
    }

    public void Update()
    {
        if (tracked.Count == 0)
            return;

        TrackedRequest[] completed = [.. tracked.Where(entry => entry.IsCompleted)];

        // Keep undelivered entries tracked so a reentrant disconnect can notify them too.
        foreach (TrackedRequest entry in completed)
        {
            if (tracked.Remove(entry))
                entry.Complete();
        }
    }

    private abstract class TrackedRequest
    {
        public abstract bool IsCompleted { get; }

        public abstract void Complete();

        public abstract void Disconnect();
    }

    private sealed class TrackedRequest<TResponse> : TrackedRequest where TResponse : IPacketResponse
    {
        private readonly Task<RequestResult<TResponse>> task;
        private readonly Func<bool> stillRelevant;
        private readonly Action<RequestResult<TResponse>> onCompleted;

        public TrackedRequest(
            Task<RequestResult<TResponse>> task,
            Func<bool> stillRelevant,
            Action<RequestResult<TResponse>> onCompleted
        )
        {
            this.task = task;
            this.stillRelevant = stillRelevant;
            this.onCompleted = onCompleted;
        }

        public override bool IsCompleted => task.IsCompleted;

        public override void Complete()
        {
            onCompleted(stillRelevant()
                ? task.GetAwaiter().GetResult()
                : RequestResult<TResponse>.ConnectionEnded());
        }

        public override void Disconnect()
            => onCompleted(RequestResult<TResponse>.ConnectionEnded());
    }
}
