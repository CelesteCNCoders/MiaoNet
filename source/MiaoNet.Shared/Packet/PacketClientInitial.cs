namespace MiaoNet.Shared;

public sealed class PacketClientInitial : IContextlessPacket<PacketClientInitial>
{
    public readonly struct Player : IRefBinarySerializable<Player>
    {
        public int ChannelID { get; }

        public int PlayerID { get; }

        public PlayerInfo PlayerInfo { get; }

        public PlayerLocation Location { get; }

        public PlayerGlobalFlags GlobalFlags { get; }

        public int[] ProtocolIDs { get; }

        public Player(
            int channelID, int playerID,
            PlayerInfo playerInfo, PlayerLocation location,
            PlayerGlobalFlags globalFlags, int[] protocolIDs
        )
        {
            ChannelID = channelID;
            PlayerID = playerID;
            PlayerInfo = playerInfo;
            Location = location;
            GlobalFlags = globalFlags;
            ProtocolIDs = protocolIDs;
        }

        public void Serialize(ref RefBinaryWriter writer)
        {
            writer.Write7BitEncodedInt(ChannelID);
            writer.Write7BitEncodedInt(PlayerID);
            writer.Write(PlayerInfo);
            writer.Write(Location);
            writer.Write((ushort)GlobalFlags);
            ModProtocolInfo.WriteIDs(ref writer, ProtocolIDs);
        }

        public static Player Deserialize(ref RefBinaryReader reader)
        {
            return new(
                reader.Read7BitEncodedInt(), reader.Read7BitEncodedInt(),
                reader.Read<PlayerInfo>(), reader.Read<PlayerLocation>(),
                (PlayerGlobalFlags)reader.ReadUInt16(), ModProtocolInfo.ReadIDs(ref reader)
            );
        }
    }

    public readonly struct Channel : IRefBinarySerializable<Channel>
    {
        public int ID { get; }

        public ChannelInfo ChannelInfo { get; }

        public Channel(int id, ChannelInfo channelInfo)
        {
            ID = id;
            ChannelInfo = channelInfo;
        }

        public void Serialize(ref RefBinaryWriter writer)
        {
            writer.Write7BitEncodedInt(ID);
            writer.Write(ChannelInfo);
        }

        public static Channel Deserialize(ref RefBinaryReader reader)
            => new(reader.Read7BitEncodedInt(), reader.Read<ChannelInfo>());
    }

    public int ChannelID { get; }

    public int PlayerID { get; }

    public PlayerInfo SelfPlayerInfo { get; }

    public IReadOnlyCollection<Channel> Channels { get; }

    public IReadOnlyCollection<ChatChannelInfo> ChatChannels { get; }

    public IReadOnlyCollection<Player> Players { get; }

    public PlayerPresenceMessage PlayerPresenceMessage { get; }

    public string JoinMessage { get; }

    public int[] ProtocolIDs { get; }

    public PacketClientInitial(
        int channelID, int playerID,
        PlayerInfo selfPlayerInfo,
        IReadOnlyCollection<Channel> channels,
        IReadOnlyCollection<ChatChannelInfo> chatChannels,
        IReadOnlyCollection<Player> players,
        PlayerPresenceMessage playerPresenceMessage,
        string joinMessage,
        int[] protocolIDs
    )
    {
        ChannelID = channelID;
        PlayerID = playerID;
        SelfPlayerInfo = selfPlayerInfo;
        Channels = channels;
        ChatChannels = chatChannels;
        Players = players;
        PlayerPresenceMessage = playerPresenceMessage;
        JoinMessage = joinMessage;
        ProtocolIDs = protocolIDs;
    }

    public static PacketClientInitial Deserialize(ref RefBinaryReader reader)
        => new PacketClientInitial(
            reader.Read7BitEncodedInt(), reader.Read7BitEncodedInt(),
            reader.Read<PlayerInfo>(),
            reader.ReadArray<Channel>(),
            reader.ReadArray<ChatChannelInfo>(),
            reader.ReadArray<Player>(),
            reader.Read<PlayerPresenceMessage>(),
            reader.ReadString(),
            ModProtocolInfo.ReadIDs(ref reader)
        );

    public void Serialize(ref RefBinaryWriter writer)
    {
        writer.Write7BitEncodedInt(ChannelID);
        writer.Write7BitEncodedInt(PlayerID);
        writer.Write(SelfPlayerInfo);
        writer.Write(Channels);
        writer.Write(ChatChannels);
        writer.Write(Players);
        writer.Write(PlayerPresenceMessage);
        writer.Write(JoinMessage);
        ModProtocolInfo.WriteIDs(ref writer, ProtocolIDs);
    }
}
