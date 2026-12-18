namespace MiaoNet.ClientShared;

public enum ConnectionEndKind
{
    Closed,
    RemoteDisconnect,
    ConnectionAborted,
    IdleTimeout,
    Error,
    Cancelled,
}
