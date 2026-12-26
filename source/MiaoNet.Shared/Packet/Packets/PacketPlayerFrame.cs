namespace MiaoNet.Shared;

public sealed class PacketPlayerFrame : IContextualPacket<PacketPlayerFrame>
{
    public bool CanBatch => true;

    public PlayerStateDelta StateDelta { get; }

    public PacketPlayerFrame(PlayerStateDelta stateDelta)
    {
        StateDelta = stateDelta;
    }

    public void Serialize(ref RefBinaryWriter writer, IPacketSerializationContext context)
    {
        writer.Write(StateDelta, context.PooledStringManager);
    }

    public static PacketPlayerFrame Deserialize(ref RefBinaryReader reader, IPacketSerializationContext context)
    {
        return new(reader.Read<PlayerStateDelta, PooledStringManager>(context.PooledStringManager));
    }
}

public sealed class PacketSampledPlayerFrame : IContextualPacket<PacketSampledPlayerFrame>
{
    public bool CanBatch => true;

    // Zero completes the pending sample immediately when switching to full rate.
    public ushort PlaybackMilliseconds { get; }
    public PlayerStateDelta StateDelta { get; }

    public PacketSampledPlayerFrame(ushort playbackMilliseconds, PlayerStateDelta stateDelta)
    {
        PlaybackMilliseconds = playbackMilliseconds;
        StateDelta = stateDelta;
    }

    public void Serialize(ref RefBinaryWriter writer, IPacketSerializationContext context)
    {
        writer.Write(PlaybackMilliseconds);
        writer.Write(StateDelta, context.PooledStringManager);
    }

    public static PacketSampledPlayerFrame Deserialize(ref RefBinaryReader reader, IPacketSerializationContext context)
        => new(reader.ReadUInt16(), reader.Read<PlayerStateDelta, PooledStringManager>(context.PooledStringManager));
}
