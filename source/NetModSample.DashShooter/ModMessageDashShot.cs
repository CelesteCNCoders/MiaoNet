using MiaoNet.Shared;

namespace MiaoNet.NetModSample.DashShooter;

internal readonly struct ModMessageDashShot : IRefBinarySerializable<ModMessageDashShot>
{
    public int ShotID { get; }
    public Vector2 Position { get; }
    public Vector2 Velocity { get; }

    public ModMessageDashShot(int shotID, Vector2 position, Vector2 velocity)
    {
        ShotID = shotID;
        Position = position;
        Velocity = velocity;
    }

    public void Serialize(ref RefBinaryWriter writer)
    {
        writer.Write7BitEncodedInt(ShotID);
        writer.Write(Position);
        writer.Write(Velocity);
    }

    public static ModMessageDashShot Deserialize(ref RefBinaryReader reader)
    {
        int shotID = reader.Read7BitEncodedInt();
        Vector2 position = reader.ReadVector2();
        Vector2 velocity = reader.ReadVector2();
        if (shotID <= 0 || !float.IsFinite(position.X) || !float.IsFinite(position.Y)
            || !float.IsFinite(velocity.X) || !float.IsFinite(velocity.Y))
            throw new InvalidDataException("Invalid Dash Shooter projectile.");
        return new(shotID, position, velocity);
    }
}
