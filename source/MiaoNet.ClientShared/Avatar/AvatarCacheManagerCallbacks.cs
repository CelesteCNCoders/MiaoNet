using System.Net;

namespace MiaoNet.ClientShared;

public readonly record struct AvatarCacheManagerCallbacks
{
    public Func<TimeSpan, CancellationToken, Task>? DelayAsync { get; init; }
    public Action<int, TimeSpan>? Retry { get; init; }
    public Action<AvatarCacheManagerEvent>? Event { get; init; }
    public Action<Exception>? MigrationError { get; init; }
    public Action<Exception>? CacheReadError { get; init; }
    public Func<string, CancellationToken, Task<IPAddress[]>>? ResolveHostAsync { get; init; }
}
