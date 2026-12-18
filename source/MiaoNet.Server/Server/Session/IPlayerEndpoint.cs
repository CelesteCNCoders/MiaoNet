using MiaoNet.Shared;

namespace MiaoNet.Server;

internal interface IPlayerEndpoint
{
    bool TryQueuePacket(PacketEnvelope envelope, IContextualPacket packet);

    bool TryQueuePacket(IContextualPacket packet) => TryQueuePacket(default, packet);

    bool TryRespond<TResponse>(PacketEnvelope requestEnvelope, TResponse response)
        where TResponse : IPacketResponse
        => TryQueuePacket(PacketEnvelope.ReplyTo(requestEnvelope.RequestID), response);

    void Disconnect(DisconnectReason reason, string? message = null);

    // False means closing and no callback. Otherwise completion may run inline, exactly once.
    bool TryRequest<TResponse>(
        IPacketRequest<TResponse> packet,
        Action<ServerRequestResult<TResponse>> completion,
        TimeSpan timeout,
        CancellationToken cancellationToken = default
    ) where TResponse : IPacketResponse;

    Task<ServerRequestResult<TResponse>> RequestAsync<TResponse>(
        IPacketRequest<TResponse> packet,
        TimeSpan timeout,
        CancellationToken cancellationToken = default
    ) where TResponse : IPacketResponse;
}
