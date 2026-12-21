using Celeste.Mod.MiaoNet;

namespace MiaoNet.UnitTest;

[TestClass]
public sealed class ChatTextLayoutTest
{
    [TestMethod]
    public void CenteredLines_UseTheirOwnWidthsAndKeepStylesAcrossBreaks()
    {
        var text = ChatText.Create("AA\\c\\uB\nC\\rDDD", ChatText.CommonColors[15]);
        var layout = new ChatTextLayout(text, 10f, static s => s.Length * 2f);

        Assert.AreEqual(8f, layout.Width);
        Assert.AreEqual(20f, layout.Height);
        CollectionAssert.AreEqual(new[] { -3f, 1f, -4f, -2f }, layout.Runs.Select(r => layout.GetX(r, 0.5f)).ToArray());
        CollectionAssert.AreEqual(new[] { -20f, -20f, -10f, -10f }, layout.Runs.Select(r => layout.GetY(r, 1f)).ToArray());
        var continued = layout.Runs[2].Segment;
        Assert.AreEqual("C", continued.Text);
        Assert.AreEqual(ChatText.CommonColors[12], continued.Color);
        Assert.AreEqual(ChatTextStyle.Underscore, continued.Style);
    }

    [TestMethod]
    public void Decorations_FollowGlyphLandmarksAndScaleLinearly()
    {
        var metrics = new ChatTextDecorationMetrics(xTop: 12f, xHeight: 24f, descenderBottom: 44f);
        var normal = metrics.Scale(1f);
        var large = metrics.Scale(2f);

        Assert.AreEqual(24f, normal.StrikeTop + normal.Thickness / 2f);
        Assert.IsGreaterThan(44f, normal.UnderlineTop);
        Assert.AreEqual(normal.StrikeTop * 2f, large.StrikeTop);
        Assert.AreEqual(normal.UnderlineTop * 2f, large.UnderlineTop);
        Assert.AreEqual(normal.Thickness * 2f, large.Thickness);
        Assert.AreEqual(1f, metrics.Scale(0.1f).Thickness);
    }

    [TestMethod]
    public void LineBreaks_PreserveBlankLinesAndTreatSplitCrLfAsOneBreak()
    {
        var text = ChatText.Create("\r\\a\n\nA\\n\r", ChatText.CommonColors[15]);
        var layout = new ChatTextLayout(text, 10f, static s => s.Length);

        Assert.AreEqual(40f, layout.Height);
        var run = layout.Runs.Single();
        Assert.AreEqual(@"A\n", run.Segment.Text);
        Assert.AreEqual(20f, layout.GetY(run, 0f));
    }
}
