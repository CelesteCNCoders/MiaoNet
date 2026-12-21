using MiaoNet.Shared;

namespace MiaoNet.ClientShared;

internal interface IMessageDefinition
{
    void Dispatch(MessageContext context, ref RefBinaryReader reader);
}
