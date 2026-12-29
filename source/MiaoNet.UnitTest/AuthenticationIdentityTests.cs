using MiaoNet.Server;
using MiaoNet.Shared;

namespace MiaoNet.UnitTest;

[TestClass]
public sealed class AuthenticationIdentityTests
{
    [TestMethod]
    public async Task CustomAuthenticationDoesNotClaimStableAccountIdentity()
    {
        PlayerInfo suppliedInfo = new(42, "custom", string.Empty, string.Empty, Color.White);
        AuthenticationResult result = await new CustomAuthenticator().AuthenticateAsync(
            RefBinarySerialization.Serialize(suppliedInfo),
            false,
            CancellationToken.None
        );

        Assert.IsFalse(result.IsFailed);
        Assert.IsFalse(result.HasUniqueAuthID);
    }

    [TestMethod]
    public async Task TestAuthenticationDoesNotClaimStableAccountIdentity()
    {
        AuthenticationResult result = await new TestAuthenticator().AuthenticateAsync([], false, CancellationToken.None);

        Assert.IsFalse(result.IsFailed);
        Assert.AreEqual(-1, result.PlayerInfo.AuthID);
        Assert.IsFalse(result.HasUniqueAuthID);
    }

    [TestMethod]
    public void AuthenticatedAccountCanExplicitlyClaimStableIdentity()
    {
        AuthenticationResult result = AuthenticationResult.Success(
            new PlayerInfo(42, "account", string.Empty, string.Empty, Color.White),
            hasUniqueAuthID: true
        );

        Assert.IsTrue(result.HasUniqueAuthID);
    }
}
