using MiaoNet.Shared;

namespace MiaoNet.NetModSample.DashShooter;

internal readonly struct ModMessageDashHit : IRefBinarySerializable<ModMessageDashHit>
{
    public int ShooterID { get; }

    public ModMessageDashHit(int shooterID)
    {
        ShooterID = shooterID;
    }

    public void Serialize(ref RefBinaryWriter writer)
        => writer.Write7BitEncodedInt(ShooterID);

    public static ModMessageDashHit Deserialize(ref RefBinaryReader reader)
    {
        int shooterID = reader.Read7BitEncodedInt();
        if (shooterID <= 0)
            throw new InvalidDataException("Invalid Dash Shooter player ID.");
        return new(shooterID);
    }
}
