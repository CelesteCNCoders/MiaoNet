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
}
