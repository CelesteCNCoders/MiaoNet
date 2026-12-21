namespace MiaoNet.Shared;

public sealed class PacketModSend : IContextlessPacket<PacketModSend>
{
    public const int MaxPayloadSize = 16384;

    public int ProtocolID { get; }
    public Audience Audience { get; }
    public byte[] Payload { get; }

    public PacketModSend(int protocolID, Audience audience, byte[] payload)
    {
        ProtocolID = protocolID;
        Audience = audience;
        Payload = payload;
    }

    public void Serialize(ref RefBinaryWriter writer)
    {
        writer.Write7BitEncodedInt(ProtocolID);
        Audience.Serialize(ref writer);
        writer.WriteSpan(Payload);
    }

    public static PacketModSend Deserialize(ref RefBinaryReader reader)
        => new(ModProtocolInfo.ReadID(ref reader), Audience.Deserialize(ref reader), ReadPayload(ref reader));

    internal static byte[] ReadPayload(ref RefBinaryReader reader)
    {
        if (reader.BytesLeft is 0 or > MaxPayloadSize)
            throw new InvalidDataException(SR.InvalidModPayload);
        return reader.ReadSpan(reader.BytesLeft).ToArray();
    }
}
