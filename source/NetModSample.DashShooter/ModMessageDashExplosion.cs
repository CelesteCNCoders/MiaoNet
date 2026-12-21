using MiaoNet.Shared;

namespace MiaoNet.NetModSample.DashShooter;

internal readonly struct ModMessageDashExplosion : IRefBinarySerializable<ModMessageDashExplosion>
{
    public int ShotID { get; }
    public Vector2 Position { get; }

    public ModMessageDashExplosion(int shotID, Vector2 position)
    {
        ShotID = shotID;
        Position = position;
    }

    public void Serialize(ref RefBinaryWriter writer)
    {
        writer.Write7BitEncodedInt(ShotID);
        writer.Write(Position);
    }

    public static ModMessageDashExplosion Deserialize(ref RefBinaryReader reader)
    {
        int shotID = reader.Read7BitEncodedInt();
        Vector2 position = reader.ReadVector2();
        if (shotID <= 0 || !float.IsFinite(position.X) || !float.IsFinite(position.Y))
            throw new InvalidDataException("Invalid Dash Shooter explosion.");
        return new(shotID, position);
    }
}
