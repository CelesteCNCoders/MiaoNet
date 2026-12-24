using System.Diagnostics.CodeAnalysis;
using MiaoNet.Shared;

namespace MiaoNet.ClientShared;

public readonly record struct RequestResult<TResponse>
    where TResponse : IPacketResponse
{
    private RequestResult(RequestResultKind kind, TResponse? response, ConnectionEndInfo? end)
    {
        Kind = kind;
        Response = response;
        End = end;
    }

    public RequestResultKind Kind { get; }

    public TResponse? Response { get; }

    /// <summary>
    /// The session end for ConnectionEnded when available. Null when the game connection
    /// becomes unavailable before the session's final outcome is delivered.
    /// </summary>
    public ConnectionEndInfo? End { get; }

    public bool IsSuccess => Kind is RequestResultKind.Success;

    public bool TryGetResponse([MaybeNullWhen(false)] out TResponse response)
    {
        response = Response!;
        return IsSuccess;
    }

    public static RequestResult<TResponse> Invalid
        => new(RequestResultKind.Invalid, default, null);

    public static RequestResult<TResponse> Success(TResponse response)
        => new(RequestResultKind.Success, response, null);

    public static RequestResult<TResponse> TimedOut
        => new(RequestResultKind.TimedOut, default, null);

    public static RequestResult<TResponse> Canceled
        => new(RequestResultKind.Canceled, default, null);

    public static RequestResult<TResponse> ConnectionEnded(ConnectionEndInfo? end = null)
        => new(RequestResultKind.ConnectionEnded, default, end);
}
