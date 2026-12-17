using MiaoNet.Shared;

namespace MiaoNet.UnitTest;

[TestClass]
public sealed class HandshakeDataTests
{
    [TestMethod]
    public void ClientName_RoundTripsThroughBinarySerialization()
    {
        HandshakeData original = new("Celeste Mod dev", LanguageCode.English, false, [1, 2, 3], []);

        HandshakeData deserialized = RefBinarySerialization.Deserialize<HandshakeData>(
            RefBinarySerialization.Serialize(original)
        );

        Assert.AreEqual("Celeste Mod dev", deserialized.ClientName);
        CollectionAssert.AreEqual(original.AuthenticationData, deserialized.AuthenticationData);
    }
}
