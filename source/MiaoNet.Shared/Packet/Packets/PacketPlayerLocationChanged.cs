namespace MiaoNet.Shared;

// client to server
public sealed class PacketPlayerLocationChanged : IContextualPacket<PacketPlayerLocationChanged>
{
    public PlayerLocation Location { get; }

    public PlayerState? InitialState { get; }

    public int MapEpoch { get; }

    public PacketPlayerLocationChanged(int mapEpoch, PlayerLocation location, PlayerState? initialState)
    {
        MapEpoch = mapEpoch;
        Location = location;
        InitialState = initialState;
    }

    public void Serialize(ref RefBinaryWriter writer, IPacketSerializationContext context)
    {
        writer.Write7BitEncodedInt(MapEpoch);
        writer.Write(Location);
        writer.WriteNullable(InitialState, context.PooledStringManager);
    }

    public static PacketPlayerLocationChanged Deserialize(ref RefBinaryReader reader, IPacketSerializationContext context)
        => new PacketPlayerLocationChanged(
            reader.Read7BitEncodedInt(),
            reader.Read<PlayerLocation>(),
            reader.ReadNullable<PlayerState, PooledStringManager>(context.PooledStringManager)
        );
}

// server to client
public sealed class PacketPlayerLocationChangedNotification
    : IContextualPacket<PacketPlayerLocationChangedNotification>
{
    public PlayerLocation Location { get; }

    public PlayerState? InitialState { get; }

    public PacketPlayerLocationChangedNotification(PlayerLocation location, PlayerState? initialState)
    {
        Location = location;
        InitialState = initialState;
    }

    public void Serialize(ref RefBinaryWriter writer, IPacketSerializationContext context)
    {
        writer.Write(Location);
        writer.WriteNullable(InitialState, context.PooledStringManager);
    }

    public static PacketPlayerLocationChangedNotification Deserialize(
        ref RefBinaryReader reader,
        IPacketSerializationContext context
    )
        => new(
            reader.Read<PlayerLocation>(),
            reader.ReadNullable<PlayerState, PooledStringManager>(context.PooledStringManager)
        );
}

// server to client
public sealed class PacketPlayerLocationChangedResponse : IContextualPacket<PacketPlayerLocationChangedResponse>
{
    /// <summary>In-map players' state snapshots (ghost data).</summary>
    public IReadOnlyCollection<PlayerMovedInitialDataWithID> Players { get; }

    public int MapEpoch { get; }

    public PacketPlayerLocationChangedResponse(int mapEpoch, IReadOnlyCollection<PlayerMovedInitialDataWithID> players)
    {
        MapEpoch = mapEpoch;
        Players = players;
    }

    public void Serialize(ref RefBinaryWriter writer, IPacketSerializationContext context)
    {
        writer.Write7BitEncodedInt(MapEpoch);
        writer.Write(Players, context.PooledStringManager);
    }

    public static PacketPlayerLocationChangedResponse Deserialize(ref RefBinaryReader reader, IPacketSerializationContext context)
        => new(
            reader.Read7BitEncodedInt(),
            reader.ReadArray<PlayerMovedInitialDataWithID, PooledStringManager>(context.PooledStringManager)
        );
}
