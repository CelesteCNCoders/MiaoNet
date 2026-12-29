namespace MiaoNet.ClientShared;

public enum RequestResultKind
{
    Invalid = 0,
    Success,
    TimedOut,
    Canceled,
    ConnectionEnded,
}
