namespace MiaoNet.Shared;

public sealed class PlayerInfo : IRefBinarySerializable<PlayerInfo>
{
    /// <summary>from authenticator</summary>
    public int AuthID { get; }

    public string Name { get; }

    public string Prefix { get; }

    public string AvatarUrl { get; }

    public Color Color { get; }

    public NameGradient? Gradient { get; }

    public string DisplayName
    {
        get
        {
            if (string.IsNullOrEmpty(Prefix))
                return Name;
            else
                return $"[{Prefix}] {Name}";
        }
    }

    public PlayerInfo(int authID, string name, string prefix, string avatarUrl, Color color, NameGradient? gradient = null)
    {
        AuthID = authID;
        Name = name;
        Prefix = prefix;
        AvatarUrl = avatarUrl;
        Gradient = gradient;
        Color = gradient is null ? color : gradient.Stops[0];
    }

    public override string ToString()
        => DisplayName;

    public void Serialize(ref RefBinaryWriter writer)
    {
        writer.Write(AuthID);
        writer.Write(Name);
        writer.Write(Prefix);
        writer.Write(AvatarUrl);
        writer.Write(Color);
        if (Gradient is null)
            writer.Write((byte)0);
        else
            Gradient.Write(ref writer);
    }

    public static PlayerInfo Deserialize(ref RefBinaryReader reader)
    {
        int id = reader.ReadInt32();
        string name = reader.ReadString();
        string prefix = reader.ReadString();
        string avatarUrl = reader.ReadString();
        Color color = reader.ReadColor();
        return new(id, name, prefix, avatarUrl, color, NameGradient.Read(ref reader, color));
    }
}
