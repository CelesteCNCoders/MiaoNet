using Celeste.Mod.MiaoNet;
using MiaoNet.Shared;

namespace MiaoNet.UnitTest;

[TestClass]
public sealed class ChatSendTargetTests
{
    private static readonly ChatChannelInfo Map = new(12, "map", "Map", "[Map]", Color.White, ChatChannelFlags.CanSend);
    private static readonly ChatChannelInfo News = new(3, "news", "News", "", Color.White, ChatChannelFlags.None);
    private static readonly ChatChannelInfo Public = new(7, "public", "Public", "", Color.White, ChatChannelFlags.CanSend);

    [TestMethod]
    public void CyclingUsesServerOrderAndRestoresTheSelectedChannelOnClose()
    {
        ChatSendTarget target = new();
        target.SetChannels([Public, News, Map]);
        Assert.AreEqual(Public.ID, target.Current?.ID);
        target.Cycle();
        Assert.AreEqual(Map.ID, target.Current?.ID);
        target.Cycle();
        Assert.AreEqual(Public.ID, target.Current?.ID);

        target.SelectChannel(Map.ID);
        target.Cycle();
        Assert.AreEqual(Public.ID, target.Current?.ID);
        target.ClearTemporaryTarget();
        Assert.AreEqual(Map.ID, target.Current?.ID);
    }

    [TestMethod]
    public void ChangingTabsOrConnectionsDiscardsTemporarySelection()
    {
        ChatSendTarget target = new();
        target.SetChannels([News, Public, Map]);
        target.FollowTab(Map.ID);
        target.Cycle();
        target.FollowTab(Map.ID);
        Assert.AreEqual(Map.ID, target.Current?.ID);
        target.FollowTab(News.ID);
        Assert.AreEqual(Public.ID, target.Current?.ID);
        target.FollowTab(null);
        Assert.AreEqual(Public.ID, target.Current?.ID);

        target.Cycle();
        target.SetChannels([News]);
        target.Cycle();
        Assert.IsNull(target.Current);
        target.SetChannels([Map, Public]);
        Assert.AreEqual(Map.ID, target.Current?.ID);
    }

    [TestMethod]
    public void DefaultRemainsTheFirstSendableChannelWhenTheTargetChanges()
    {
        ChatSendTarget target = new();
        target.SetChannels([Public, News, Map]);
        Assert.AreEqual(Public.ID, target.Default?.ID);
        target.Cycle();
        Assert.AreEqual(Map.ID, target.Current?.ID);
        Assert.AreEqual(Public.ID, target.Default?.ID);
        target.FollowTab(Map.ID);
        target.Cycle();
        Assert.AreEqual(Public.ID, target.Current?.ID);
        target.FollowTab(News.ID);
        Assert.AreEqual(Public.ID, target.Current?.ID);
        target.SetChannels([News, Map, Public]);
        Assert.AreEqual(Map.ID, target.Default?.ID);
        target.SetChannels([]);
        Assert.IsNull(target.Current);
        Assert.IsNull(target.Default);
    }
}
