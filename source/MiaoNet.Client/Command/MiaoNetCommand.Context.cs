using MiaoNet.ClientShared;
using MiaoNet.Shared;

namespace Celeste.Mod.MiaoNet;

public sealed partial class MiaoNetCommand
{
    public readonly struct Context
    {
        public MiaoNetContext MiaoNetContext { get; }

        public IReadOnlyList<string> Segments { get; }

        public Context(MiaoNetContext miaoNetContext, IReadOnlyList<string> segments)
        {
            MiaoNetContext = miaoNetContext;
            Segments = segments;
        }

        public void QueuePacket(IContextualPacket packet)
            => MiaoNetContext.QueuePacket(packet);

        /// <summary>
        /// Sends a request. The completion callback runs once on the game main thread,
        /// including when the connection becomes unavailable before delivery.
        /// </summary>
        public void Request<TResponse>(
            IPacketRequest<TResponse> packet,
            Action<RequestResult<TResponse>> onCompleted,
            TimeSpan? timeout = null
        ) where TResponse : IPacketResponse
            => MiaoNetContext.Request(packet, onCompleted, timeout);

        public void AddLocalChat(ChatText message)
            => MiaoNetContext.ChatComponent.AddLocalChat(message);

        public void TipMessage(string message)
            => AddLocalChat(MiaoNetChatText.CreateCommandTip(message));

        public void TipErrorMessage(string message)
            => AddLocalChat(MiaoNetChatText.CreateCommandError(message));
    }
}
