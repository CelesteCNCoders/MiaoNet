using Celeste.Mod.MiaoNet;

namespace MiaoNet.UnitTest;

[TestClass]
public class PlayerScopeFilterTest
{
    [TestMethod]
    public void PlayerSegments_MapToFilters()
    {
        Assert.AreEqual(PlayerScopeFilter.Any, CommandSegmentType.Player.ToPlayerScopeFilter());
        Assert.AreEqual(PlayerScopeFilter.SameChannel, CommandSegmentType.PlayerSameChannel.ToPlayerScopeFilter());
        Assert.AreEqual(PlayerScopeFilter.SameChannelOrSelf, CommandSegmentType.PlayerSameChannelOrSelf.ToPlayerScopeFilter());
        Assert.AreEqual(PlayerScopeFilter.SameMap, CommandSegmentType.PlayerSameMap.ToPlayerScopeFilter());
    }

    [TestMethod]
    public void NonPlayerSegment_Throws()
        => Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => CommandSegmentType.Text.ToPlayerScopeFilter());
}
