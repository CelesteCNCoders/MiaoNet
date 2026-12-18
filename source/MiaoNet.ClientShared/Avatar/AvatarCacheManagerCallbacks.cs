namespace MiaoNet.ClientShared;

public readonly record struct AvatarCacheManagerCallbacks
{
    public Func<TimeSpan, Task>? DelayAsync { get; init; }
    public Action<int, TimeSpan>? Retry { get; init; }
    public Action<AvatarCacheManagerEvent>? Event { get; init; }
    public Action<Exception>? MigrationError { get; init; }
    public Action<Exception>? CacheReadError { get; init; }
}
