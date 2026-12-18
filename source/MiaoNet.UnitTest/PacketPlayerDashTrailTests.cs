using MiaoNet.Shared;

namespace MiaoNet.UnitTest;

[TestClass]
public sealed class PacketPlayerDashTrailTests
{
    [TestMethod]
    public void RoundTripsTrailPositionScaleAndColor()
    {
        PacketPlayerDashTrail packet = new(new Vector2(12.5f, -4f), new Vector2(0.75f, 1.25f), new Color(12, 34, 56, 78));

        PacketPlayerDashTrail copy = RefBinarySerialization.Deserialize<PacketPlayerDashTrail>(
            RefBinarySerialization.Serialize(packet)
        );

        Assert.AreEqual(packet.Position, copy.Position);
        Assert.AreEqual(packet.Scale, copy.Scale);
        Assert.AreEqual(packet.Color, copy.Color);
    }
}
