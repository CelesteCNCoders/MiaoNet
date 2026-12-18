namespace MiaoNet.ClientShared;

public readonly record struct AvatarCacheManagerEvent(AvatarCacheManagerEventKind Kind, Uri? Uri = null);
