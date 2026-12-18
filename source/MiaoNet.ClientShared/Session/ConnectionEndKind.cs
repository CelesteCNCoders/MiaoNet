namespace MiaoNet.ClientShared;

public enum ConnectionEndKind
{
    Closed,
    RemoteDisconnect,
    IdleTimeout,
    Error,
    Cancelled,
}
