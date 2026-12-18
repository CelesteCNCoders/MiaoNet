using MiaoNet.Shared;

namespace MiaoNet.Server;

internal enum ServerRequestResultKind
{
    Invalid,
    Success,
    TimedOut,
    Canceled,
    ConnectionEnded,
    RequestLimitExceeded
}

internal readonly record struct ServerRequestResult<TResponse>(ServerRequestResultKind Kind, TResponse? Response = default)
    where TResponse : IPacketResponse;
