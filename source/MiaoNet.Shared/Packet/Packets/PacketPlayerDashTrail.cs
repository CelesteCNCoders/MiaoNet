namespace MiaoNet.Shared;

public sealed class PacketPlayerDashTrail : IContextlessPacket<PacketPlayerDashTrail>
{
    public Vector2 Position { get; }

    public Vector2 Scale { get; }

    public Color Color { get; }

    public PacketPlayerDashTrail(Vector2 position, Vector2 scale, Color color)
    {
        Position = position;
        Scale = scale;
        Color = color;
    }

    public void Serialize(ref RefBinaryWriter writer)
    {
        writer.Write(Position);
        writer.Write(Scale);
        writer.Write(Color);
    }

    public static PacketPlayerDashTrail Deserialize(ref RefBinaryReader reader)
        => new(reader.ReadVector2(), reader.ReadVector2(), reader.ReadColor());
}
