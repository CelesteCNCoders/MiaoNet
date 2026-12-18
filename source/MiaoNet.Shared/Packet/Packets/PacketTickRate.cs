namespace MiaoNet.Shared;

public sealed class PacketTickRate : IContextlessPacket<PacketTickRate>
{
    public const int Default = 60;
    public int TickRate { get; }

    public PacketTickRate(int tickRate)
    {
        TickRate = tickRate;
    }

    public static bool IsValid(int tickRate) => tickRate is >= 1 and <= 60;

    internal static int ReadTickRate(ref RefBinaryReader reader)
    {
        int value = reader.ReadByte();
        return IsValid(value) ? value : throw new InvalidDataException(SR.InvalidTickRate);
    }

    public static PacketTickRate Deserialize(ref RefBinaryReader reader) => new(ReadTickRate(ref reader));

    public void Serialize(ref RefBinaryWriter writer) => writer.Write((byte)TickRate);
}
