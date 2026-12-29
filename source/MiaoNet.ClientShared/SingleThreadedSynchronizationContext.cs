using System.Collections.Concurrent;

namespace MiaoNet.ClientShared;

internal sealed class SingleThreadedSynchronizationContext : SynchronizationContext
{
    private readonly BlockingCollection<(SendOrPostCallback, object?)> callbacks;
    private readonly int owningThreadId;

    public SingleThreadedSynchronizationContext()
    {
        callbacks = new();
        owningThreadId = Environment.CurrentManagedThreadId;
    }

    public override void Post(SendOrPostCallback d, object? state)
        => callbacks.Add((d, state));

    public override void Send(SendOrPostCallback d, object? state)
    {
        if (Environment.CurrentManagedThreadId != owningThreadId)
            throw new InvalidOperationException(ClientSharedSR.SynchronousDispatchMustHappenOnOwningConnectionThread);

        d(state);
    }

    public void ProcessLoop(Task lifetime)
    {
        SetSynchronizationContext(this);
        lifetime.GetAwaiter().OnCompleted(callbacks.CompleteAdding);
        foreach (var item in callbacks.GetConsumingEnumerable())
            item.Item1(item.Item2);
    }
}