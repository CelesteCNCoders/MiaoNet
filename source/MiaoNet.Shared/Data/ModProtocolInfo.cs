namespace MiaoNet.Shared;

public readonly record struct ModProtocolInfo : IRefBinarySerializable<ModProtocolInfo>
{
    public const int MaxCount = 64;
    public const int MaxNameLength = 128;

    public string Name { get; }
    public ushort Version { get; }

    public ModProtocolInfo(string name, ushort version)
    {
        Name = name;
        Version = version;
    }

    public static bool IsValidName(string name)
        => !string.IsNullOrWhiteSpace(name) && name.Length <= MaxNameLength && !name.Any(char.IsControl);

    public void Serialize(ref RefBinaryWriter writer)
    {
        writer.Write(Name);
        writer.Write(Version);
    }

    public static ModProtocolInfo Deserialize(ref RefBinaryReader reader)
    {
        string name = reader.ReadString();
        if (!IsValidName(name))
            throw new InvalidDataException(SR.InvalidModProtocol);
        return new(name, reader.ReadUInt16());
    }

    internal static void WriteIDs(ref RefBinaryWriter writer, int[] ids)
    {
        writer.Write((byte)ids.Length);
        foreach (int id in ids)
            writer.Write7BitEncodedInt(id);
    }

    internal static int ReadID(ref RefBinaryReader reader)
    {
        int id = reader.Read7BitEncodedInt();
        return id > 0 ? id : throw new InvalidDataException(SR.InvalidModProtocol);
    }

    internal static int[] ReadIDs(ref RefBinaryReader reader)
    {
        int count = reader.ReadByte();
        if (count > MaxCount)
            throw new InvalidDataException(SR.InvalidModProtocol);
        if (count == 0)
            return [];
        int[] ids = new int[count];
        for (int i = 0; i < count; i++)
        {
            ids[i] = ReadID(ref reader);
            if (ids.AsSpan(0, i).Contains(ids[i]))
                throw new InvalidDataException(SR.InvalidModProtocol);
        }
        return ids;
    }
}
