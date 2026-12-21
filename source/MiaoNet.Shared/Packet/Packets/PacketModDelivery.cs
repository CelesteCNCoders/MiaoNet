namespace MiaoNet.Shared;

public sealed class PacketModDelivery : IContextlessPacket<PacketModDelivery>
{
    public int ProtocolID { get; }
    public byte[] Payload { get; }

    public PacketModDelivery(int protocolID, byte[] payload)
    {
        ProtocolID = protocolID;
        Payload = payload;
    }

    public void Serialize(ref RefBinaryWriter writer)
    {
        writer.Write7BitEncodedInt(ProtocolID);
        writer.WriteSpan(Payload);
    }

    public static PacketModDelivery Deserialize(ref RefBinaryReader reader)
        => new(ModProtocolInfo.ReadID(ref reader), PacketModSend.ReadPayload(ref reader));
}
