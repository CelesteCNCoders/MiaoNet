using Celeste.Mod.MiaoNet;

namespace MiaoNet.UnitTest;

[TestClass]
public sealed class ChatUILayoutTest
{
    [TestMethod]
    public void IdleMessages_RequireHalfVisibilityAndAtMostOneLineOfOverflow()
    {
        var layout = new ChatUILayout(600, 1, 20, false, 0.5f);
        Assert.IsTrue(layout.FitsIdleMessage(layout.MessageTop + 12, 24));
        Assert.IsFalse(layout.FitsIdleMessage(layout.MessageTop + 11, 24));
        Assert.IsTrue(layout.FitsIdleMessage(layout.MessageTop + 44, 64));
        Assert.IsFalse(layout.FitsIdleMessage(layout.MessageTop + 43, 64));
    }

    [TestMethod]
    public void FullHeight_RespectsScreenMarginEvenWhenMostOfMessageFits()
    {
        var layout = new ChatUILayout(600, 1, 20, false, 1f);
        Assert.IsFalse(layout.FitsIdleMessage(layout.MessageTop + 19, 20));
        Assert.AreEqual(ChatUILayout.Margin, layout.IdleClipTop(20, 0));
    }

    [TestMethod]
    public void OversizedLatestMessage_ShowsWholeLinesWithinOverflowAllowance()
    {
        var layout = new ChatUILayout(600, 1, 20, false, 0.1f);
        float top = layout.IdleClipTop(204, 2);
        Assert.AreEqual(60f, layout.MessageBottom - 2 - top);
    }
}
