using Celeste.Mod.ChatInputBox;
using Celeste.Mod.MiaoNet;
using MiaoNet.ClientShared;
using MiaoNet.Shared;

namespace MiaoNet.UnitTest;

[TestClass]
public sealed class NameTextureCacheTests
{
    private sealed class Texture : IDisposable
    {
        internal int Disposals;
        public void Dispose() => Disposals++;
    }

    [TestMethod]
    public void CacheCoalescesMissesAndReleasesLeastRecentlyUsedTextures()
    {
        var cache = new NameTextureCache<int, Texture>(3, 20);
        Texture first = new(), second = new(), third = new();
        Assert.IsNull(cache.FindOrQueue(1));
        Assert.IsNull(cache.FindOrQueue(1));
        Assert.IsNull(cache.FindOrQueue(2));
        Assert.AreEqual(2, cache.PendingCount);
        cache.Prepare(1, _ => (first, 10));
        Assert.AreEqual(1, cache.PendingCount);
        cache.Prepare(4, _ => (second, 10));
        Assert.AreSame(first, cache.FindOrQueue(1));
        Assert.IsNull(cache.FindOrQueue(3));
        cache.Prepare(4, _ => (third, 10));
        Assert.AreEqual(1, second.Disposals);
        Assert.AreEqual(20, cache.Pixels);
        Assert.AreSame(first, cache.FindOrQueue(1));
        Assert.AreSame(third, cache.FindOrQueue(3));
        cache.FindOrQueue(99);
        cache.Clear();
        cache.Clear();
        Assert.AreEqual(1, first.Disposals);
        Assert.AreEqual(1, third.Disposals);
        Assert.AreEqual(0, cache.PendingCount);
        Assert.AreEqual(0, cache.Pixels);
        Assert.AreEqual(0, cache.Count);
    }

    [TestMethod]
    public void BadNamesAndPendingRequestsAreBounded()
    {
        var cache = new NameTextureCache<int, Texture>(2, 32);
        for (int i = 0; i < 100; i++)
            cache.FindOrQueue(i);
        Assert.AreEqual(2, cache.PendingCount);
        Texture huge = new();
        cache.Prepare(2, key => key == 0 ? (huge, 100) : (null, 0));
        Assert.AreEqual(1, huge.Disposals);
        Assert.IsNull(cache.FindOrQueue(0));
        Assert.AreEqual(0, cache.PendingCount);
        cache.FindOrQueue(3);
        cache.Prepare(1, _ => (null, 0));
        Assert.AreEqual(2, cache.Count);
        Assert.AreEqual(0, cache.Pixels);
    }

    [TestMethod]
    public void OnlySenderSegmentsCarryGradientAndAvatarIsOutsideText()
    {
        var (color, gradient) = NameGradient.Parse("V|#123456|#ABCDEF");
        var player = new PlayerInfo(1, "喵", "Title", "", color, gradient);
        var name = new PlayerName(player, ":\0mn_avt_1: ");
        Assert.AreEqual("[Title] 喵", name.Text);
        var sender = name.AsSegment();
        Assert.AreSame(name, sender.Decoration);
        Assert.AreEqual(":\0mn_avt_1: [Title] 喵", sender.Text);
        Assert.AreEqual(color, sender.Color);
        Assert.AreEqual("[Title] 喵", new PlayerName(player, "").AsSegment().Text);
        var plain = new PlayerName(new PlayerInfo(2, "喵", "", "", Color.White), "");
        Assert.AreEqual("喵", plain.FullText);
        Assert.IsNull(plain.AsSegment().Decoration);
        foreach (var part in ChatText.Parse("V|#FF0000|#00FF00", Color.White))
            Assert.IsNull(part.Decoration);
    }
}
