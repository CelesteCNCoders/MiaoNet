namespace MiaoNet.ClientShared;

public static class ClientSharedSR
{
    public const string SynchronousDispatchMustHappenOnOwningConnectionThread
        = "Synchronous dispatch must happen on the owning connection thread.";
    public const string ConnectTimeoutMustBePositive
        = "ConnectTimeout must be positive.";
    public const string IdleTimeoutMustBePositive
        = "IdleTimeout must be positive.";
    public const string RequestTimeoutMustBePositiveAndAtMost
        = "The request timeout must be positive and at most {0}.";
    public const string ResponseCarriesUnexpectedPacketType
        = "Response {0} carries {1}, but the pending request expects {2}.";
    public const string AvatarUrlMustBeAbsoluteHttpsWithoutCredentials
        = "Avatar URL must be an absolute HTTPS URL without credentials.";
    public const string AvatarMustBeSupportedPngWithinDimensionLimit
        = "Avatar is not a supported PNG or exceeds the dimension limit.";
    public const string AvatarRedirectMustBeAbsoluteHttpsWithoutCredentials
        = "Avatar redirect must target an absolute HTTPS URL without credentials.";
    public const string AvatarHostMustResolveToPublicAddress
        = "Avatar host does not resolve to a public IP address.";
    public const string AvatarRedirectChainMustBeValidAndWithinLimit
        = "Avatar download has a missing or excessive redirect chain.";
    public const string AvatarMustNotExceedMaximumDownloadSize
        = "Avatar is larger than the allowed download size.";
    public const string FailedToRemoveLegacyAvatarCacheFile
        = "Failed to remove legacy avatar cache file '{0}'.";
}
