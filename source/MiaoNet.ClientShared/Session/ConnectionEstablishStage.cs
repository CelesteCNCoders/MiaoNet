namespace MiaoNet.ClientShared;

public enum ConnectionEstablishStage
{
    Resolving,
    Tcp,
    Tls,
    VersionCheck,
    Authenticating,
    Initializing,
}
