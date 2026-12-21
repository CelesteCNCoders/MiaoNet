namespace MiaoNet.Shared;

public sealed class PacketPlayerJoined : IContextlessPacket<PacketPlayerJoined>
{
    public int ChannelID { get; }

    public int PlayerID { get; }

    public PlayerInfo PlayerInfo { get; }

    public int[] ProtocolIDs { get; }

    public PacketPlayerJoined(int channelID, int playerID, PlayerInfo playerInfo, int[] protocolIDs)
    {
        ChannelID = channelID;
        PlayerID = playerID;
        PlayerInfo = playerInfo;
        ProtocolIDs = protocolIDs;
    }

    public void Serialize(ref RefBinaryWriter writer)
    {
        writer.Write7BitEncodedInt(ChannelID);
        writer.Write7BitEncodedInt(PlayerID);
        writer.Write(PlayerInfo);
        ModProtocolInfo.WriteIDs(ref writer, ProtocolIDs);
    }

    public static PacketPlayerJoined Deserialize(ref RefBinaryReader reader)
        => new(
            reader.Read7BitEncodedInt(), reader.Read7BitEncodedInt(),
            reader.Read<PlayerInfo>(), ModProtocolInfo.ReadIDs(ref reader)
        );
}
