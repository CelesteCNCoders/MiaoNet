using System.Globalization;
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

    private static readonly Color DefaultColor = ChatText.CommonColors[15];

    [TestMethod]
    public void Layout_PreservesStyleAcrossAutomaticBreaks()
    {
        var text = new ChatText([
            new(ChatTextStyle.Underscore, DefaultColor, "ab cd ef")
        ]);
        var layout = new ChatTextLayout(text, 1f, value => value.Length, 2f);

        Assert.AreEqual(3f, layout.Height);
        Assert.AreEqual("ab", layout.Runs[0].Segment.Text);
        Assert.AreEqual("cd", layout.Runs[1].Segment.Text);
        Assert.AreEqual("ef", layout.Runs[2].Segment.Text);
        Assert.IsTrue(layout.Runs.All(s => s.Segment.Style == ChatTextStyle.Underscore));
    }

    [TestMethod]
    public void Layout_BreaksOverlongWordByTextElement()
    {
        var text = new ChatText([
            new(ChatTextStyle.None, DefaultColor, "abcdef")
        ]);
        var layout = new ChatTextLayout(text, 1f, value => value.Length, 2f);

        Assert.AreEqual(3f, layout.Height);
        Assert.AreEqual("ab", layout.Runs[0].Segment.Text);
        Assert.AreEqual("cd", layout.Runs[1].Segment.Text);
        Assert.AreEqual("ef", layout.Runs[2].Segment.Text);
        Assert.AreEqual(2f, layout.Width);
    }

    [TestMethod]
    public void Layout_DoesNotSplitCombiningTextElements()
    {
        const string combiningTextElement = "e\u0301";
        var text = new ChatText([
            new(ChatTextStyle.None, DefaultColor, $"a{combiningTextElement}b")
        ]);
        var layout = new ChatTextLayout(text, 1f, value => StringInfo.ParseCombiningCharacters(value).Length, 1f);

        Assert.AreEqual(3f, layout.Height);
        Assert.AreEqual("a", layout.Runs[0].Segment.Text);
        Assert.AreEqual(combiningTextElement, layout.Runs[1].Segment.Text);
        Assert.AreEqual("b", layout.Runs[2].Segment.Text);
    }

    [TestMethod]
    public void Layout_PreservesStyleAndColorAcrossSegments()
    {
        var red = new Color(255, 0, 0, 255);
        var text = new ChatText([
            new(ChatTextStyle.Underscore, red, "ab "),
            new(ChatTextStyle.None, DefaultColor, "cd")
        ]);
        var layout = new ChatTextLayout(text, 1f, value => value.Length, 2f);

        Assert.AreEqual(2f, layout.Height);
        Assert.AreEqual("ab", layout.Runs[0].Segment.Text);
        Assert.AreEqual("cd", layout.Runs[1].Segment.Text);
        Assert.AreEqual(ChatTextStyle.Underscore, layout.Runs[0].Segment.Style);
        Assert.AreEqual(red, layout.Runs[0].Segment.Color);
        Assert.AreEqual(ChatTextStyle.None, layout.Runs[1].Segment.Style);
        Assert.AreEqual(DefaultColor, layout.Runs[1].Segment.Color);
    }

    [TestMethod]
    public void Layout_DropsLeadingAndOverflowingWhitespace()
    {
        var text = new ChatText([
            new(ChatTextStyle.None, DefaultColor, "  ab cd  ")
        ]);
        var layout = new ChatTextLayout(text, 1f, value => value.Length, 2f);

        Assert.AreEqual(2f, layout.Height);
        Assert.AreEqual("ab", layout.Runs[0].Segment.Text);
        Assert.AreEqual("cd", layout.Runs[1].Segment.Text);
        Assert.IsLessThanOrEqualTo(2f, layout.Width);
    }

    [TestMethod]
    public void Wrapping_KeepsWordsTogetherAcrossStyleChangesAndHonorsHardBreaks()
    {
        var text = new ChatText([
            new(DefaultColor, "ab c"),
            new(ChatTextStyle.Underscore, DefaultColor, "de\r"),
            new(DefaultColor, "\n\nxy")
        ]);
        var layout = new ChatTextLayout(text, 1f, value => value.Length, 4f);

        CollectionAssert.AreEqual(new[] { "ab", "c", "de", "xy" }, layout.Runs.Select(r => r.Segment.Text).ToArray());
        CollectionAssert.AreEqual(new[] { 0, 1, 1, 3 }, layout.Runs.Select(r => r.Line).ToArray());
        Assert.AreEqual(1f, layout.Runs[2].X);
    }
}
