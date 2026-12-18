namespace MiaoNet.ClientShared;

public enum AvatarCacheManagerEventKind
{
    CacheHit,
    RequestStarted,
    Revalidating,
    NotModified,
    Updated,
    MigrationStarted,
    MigrationCompleted
}
