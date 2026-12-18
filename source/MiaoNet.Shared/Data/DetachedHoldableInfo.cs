namespace MiaoNet.Shared;

public readonly struct DetachedHoldableInfo
{
    public int ID { get; }
    public HoldableType Type { get; }
    public Vector2 Position { get; }
    public byte Opacity { get; }
    public PooledString Animation { get; }
    public ushort AnimationFrame { get; }
    public Vector2 Scale { get; }
    public float Rotation { get; }

    public DetachedHoldableInfo(
        int id, HoldableType type, Vector2 position, byte opacity,
        PooledString animation = default, ushort animationFrame = 0,
        Vector2 scale = default, float rotation = 0f
    )
    {
        ID = id;
        Type = type;
        Position = position;
        Opacity = opacity;
        Animation = animation;
        AnimationFrame = animationFrame;
        Scale = scale;
        Rotation = rotation;
    }

    internal static void Write(ref RefBinaryWriter writer, PooledStringManager strings, DetachedHoldableInfo[] items)
    {
        writer.Write(checked((byte)items.Length));
        foreach (var item in items)
        {
            writer.Write7BitEncodedInt(item.ID);
            writer.Write((byte)item.Type);
            writer.Write(item.Position);
            writer.Write(item.Opacity);
            if (item.Type == HoldableType.Jelly)
            {
                writer.Write(item.Animation, strings);
                writer.Write(item.AnimationFrame);
                writer.Write(item.Scale);
                writer.Write(item.Rotation);
            }
        }
    }

    // The server runs this same reader before forwarding player frames. If validation throws here,
    // the server rejects the sender's frame before it can reach other clients.
    internal static DetachedHoldableInfo[] Read(ref RefBinaryReader reader, PooledStringManager strings)
    {
        int count = reader.ReadByte();
        if (count == 0)
            return [];
        var items = new DetachedHoldableInfo[count];
        int previous = 0;
        for (int i = 0; i < count; i++)
        {
            int id = reader.Read7BitEncodedInt();
            var type = (HoldableType)reader.ReadByte();
            if (id <= previous || type is not (HoldableType.Jelly or HoldableType.Theo))
                throw new InvalidDataException(SR.InvalidDetachedHoldableIDOrType);
            previous = id;
            Vector2 position = reader.ReadVector2();
            byte opacity = reader.ReadByte();
            PooledString animation = default;
            ushort animationFrame = 0;
            Vector2 scale = default;
            float rotation = 0f;
            if (type == HoldableType.Jelly)
            {
                animation = reader.Read<PooledString, PooledStringManager>(strings);
                animationFrame = reader.ReadUInt16();
                scale = reader.ReadVector2();
                rotation = reader.ReadSingle();
            }
            if (!float.IsFinite(position.X) || !float.IsFinite(position.Y) ||
                !float.IsFinite(scale.X) || !float.IsFinite(scale.Y) || !float.IsFinite(rotation))
                throw new InvalidDataException(SR.InvalidDetachedHoldableTransform);
            items[i] = new(id, type, position, opacity, animation, animationFrame, scale, rotation);
        }
        return items;
    }
}
