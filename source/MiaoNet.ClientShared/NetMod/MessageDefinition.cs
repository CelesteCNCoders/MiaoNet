using MiaoNet.Shared;

namespace MiaoNet.ClientShared;

internal sealed class MessageDefinition<T> : IMessageDefinition where T : IRefBinarySerializable<T>
{
    private readonly Delegate[] handlers;
    
    internal ushort ID { get; }

    internal MessageDefinition(ushort id, Action<MessageContext, T> handler)
    {
        ID = id;
        handlers = handler.GetInvocationList();
    }

    void IMessageDefinition.Dispatch(MessageContext context, ref RefBinaryReader reader)
    {
        T message = T.Deserialize(ref reader);
        if (reader.BytesLeft != 0)
            throw new InvalidDataException(ClientSharedSR.UnexpectedTrailingModMessageData);
        Invoke(context, message);
    }

    internal void Invoke(MessageContext context, T message)
    {
        foreach (Action<MessageContext, T> handler in handlers.Cast<Action<MessageContext, T>>())
        {
            if (!context.Session.IsConnected)
                break;
            try
            {
                handler(context, message);
            }
            catch (Exception ex)
            {
                context.Session.LogError(ex);
            }
        }
    }
}
