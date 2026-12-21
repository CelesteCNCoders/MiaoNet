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
    public const string InvalidModProtocolName
         = "Invalid mod protocol name.";
    public const string RegisteredModProtocolDefinitionsAreFrozen 
        = "Registered protocol definitions are frozen.";
    public const string MessageTypeAlreadyDefined 
        = "Message type {0} is already defined.";
    public const string MessageTypeNotDefinedOnProtocol 
        = "Message type {0} is not defined on protocol {1}.";
    public const string ModProtocolAlreadyRegistered 
        = "The mod protocol is already registered.";
    public const string TooManyModProtocols 
        = "Too many mod protocols.";
    public const string UnexpectedTrailingModMessageData 
        = "Unexpected trailing mod message data.";
    public const string UnexpectedNetModProtocolCount 
        = "Server returned an unexpected number of NetMod protocol IDs.";
}
