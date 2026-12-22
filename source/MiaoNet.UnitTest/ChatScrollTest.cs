using Celeste.Mod.MiaoNet;

namespace MiaoNet.UnitTest;

[TestClass]
public sealed class ChatScrollTest
{
    [TestMethod]
    public void Arrival_FollowsBottomButPreservesHistoryPosition()
    {
        var scroll = new ChatScroll<float>(height => height);
        List<float> items = [30, 20, 10];
        items.Add(15);
        Assert.AreEqual(3, scroll.BottomIndex(items.Count));
        scroll.Move(items, 28, 25);
        items.Add(40);
        Assert.AreEqual(1, scroll.BottomIndex(items.Count));
        Assert.AreEqual(3f, scroll.Offset);
        scroll.Move(items, -68, 25);
        Assert.IsTrue(scroll.IsAtBottom);
    }

    [TestMethod]
    public void ScrollPastStart_AlignsOldestMessageAndAdaptsToViewport()
    {
        var scroll = new ChatScroll<float>(height => height);
        float[] items = [10, 40, 20];
        scroll.Move(items, 100, 25);
        Assert.AreEqual(1, scroll.BottomIndex(items.Length));
        Assert.AreEqual(25f, scroll.Offset);
        scroll.Move(items, 0, 60);
        Assert.AreEqual(2, scroll.BottomIndex(items.Length));
        Assert.AreEqual(10f, scroll.Offset);
        scroll.Move(items, 0, 80);
        Assert.IsTrue(scroll.IsAtBottom);
    }

    [TestMethod]
    public void FoldingOlderMessage_KeepsAnchorWithoutMeasuringDistantHistory()
    {
        var scroll = new ChatScroll<float>(height => height > 0 ? height : throw new InvalidOperationException());
        List<float> items = [-1, 10, 50, 20, 30];
        scroll.Move(items, 35, 30);
        scroll.Remove(1);
        items.RemoveAt(1);
        items.Add(10);
        scroll.Move(items, 0, 30);
        Assert.AreEqual(20f, items[scroll.BottomIndex(items.Count)]);
        Assert.AreEqual(5f, scroll.Offset);
    }
}
