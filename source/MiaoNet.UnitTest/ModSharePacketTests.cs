using MiaoNet.Shared;

namespace MiaoNet.UnitTest;

[TestClass]
public sealed class ModSharePacketTests
{
    [TestMethod]
    public void ModShareRequestRoundTripsTargetAndMap()
    {
        PacketModShareRequest packet = new(42, new PlayerMapLocation("Collab/Map", AreaMode.BSide), LanguageCode.SChinese);

        PacketModShareRequest result = RefBinarySerialization.Deserialize<PacketModShareRequest>(
            RefBinarySerialization.Serialize(packet)
        );

        Assert.AreEqual(packet.TargetPlayerID, result.TargetPlayerID);
        Assert.AreEqual(packet.Map, result.Map);
        Assert.AreEqual(packet.Language, result.Language);
    }

    [TestMethod]
    public void ModInfoRequestRoundTripsLanguage()
    {
        PacketModInfoRequest packet = new(new PlayerMapLocation("Collab/Map", AreaMode.Normal), LanguageCode.English);

        PacketModInfoRequest result = RefBinarySerialization.Deserialize<PacketModInfoRequest>(
            RefBinarySerialization.Serialize(packet)
        );

        Assert.AreEqual(packet.Map, result.Map);
        Assert.AreEqual(packet.Language, result.Language);
    }

    [TestMethod]
    public void ModShareRequestFallsBackToEnglishForUnknownLanguage()
    {
        byte[] data = RefBinarySerialization.Serialize(
            new PacketModShareRequest(42, new PlayerMapLocation("Collab/Map", AreaMode.Normal), LanguageCode.English)
        );
        data[^1] = byte.MaxValue;

        PacketModShareRequest result = RefBinarySerialization.Deserialize<PacketModShareRequest>(data);
        Assert.AreEqual(LanguageCode.English, result.Language);
    }

    [TestMethod]
    public void ModInfoResponseRoundTripsRecommendedMod()
    {
        PacketModInfoResponse packet = new(
            PacketModInfoResponse.Result.Success,
            "CollabUtils2",
            "Collab Utilities",
            new Version(1, 2, 3)
        );

        PacketModInfoResponse result = RefBinarySerialization.Deserialize<PacketModInfoResponse>(
            RefBinarySerialization.Serialize(packet)
        );

        Assert.AreEqual(packet.Status, result.Status);
        Assert.AreEqual(packet.ModID, result.ModID);
        Assert.AreEqual(packet.ModName, result.ModName);
        Assert.AreEqual(packet.ModVersion, result.ModVersion);
    }

    [TestMethod]
    public void ModShareResponseRoundTripsVersionWithoutStringParsing()
    {
        PacketModShareResponse packet = new(
            PacketModShareResponse.Result.Success,
            "CollabUtils2",
            "Collab Utilities",
            new Version(1, 2, 3)
        );

        PacketModShareResponse result = RefBinarySerialization.Deserialize<PacketModShareResponse>(
            RefBinarySerialization.Serialize(packet)
        );

        Assert.AreEqual(packet.Status, result.Status);
        Assert.AreEqual(packet.ModID, result.ModID);
        Assert.AreEqual(packet.ModName, result.ModName);
        Assert.AreEqual(packet.ModVersion, result.ModVersion);
    }
}
