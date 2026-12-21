using MiaoNet.Shared;

namespace MiaoNet.ClientShared;

internal sealed class ModProtocolSnapshot
{
    public IReadOnlyList<ModProtocolInfo> Protocols { get; }

    internal ModProtocolSnapshot(IEnumerable<ModProtocolInfo> protocols)
    {
        Protocols = Array.AsReadOnly(protocols.ToArray());
    }
}
