using Celeste.Mod.MiaoNet;

namespace MiaoNet.UnitTest;

[TestClass]
public sealed class TextInputViewportTests
{
    [TestMethod]
    public void Update_ScrollsRightForCaretAndKeepsStartWhileCaretMovesLeft()
    {
        var viewport = new TextInputViewport();

        TextInputView endView = viewport.Update(Line("abcdef", 6), 3f, 1f, MeasureCharacters, out bool recalculated);

        Assert.IsTrue(recalculated);
        Assert.AreEqual(3, endView.Start);
        Assert.AreEqual(6, endView.End);
        Assert.AreEqual(3f, endView.CaretOffset);

        TextInputView movingLeft = viewport.Update(Line("abcdef", 5), 3f, 1f, MeasureCharacters, out recalculated);

        Assert.IsTrue(recalculated);
        Assert.AreEqual(3, movingLeft.Start);
        Assert.AreEqual(6, movingLeft.End);
        Assert.AreEqual(2f, movingLeft.CaretOffset);

        movingLeft = viewport.Update(Line("abcdef", 3), 3f, 1f, MeasureCharacters, out _);
        Assert.AreEqual(3, movingLeft.Start);
        Assert.AreEqual(0f, movingLeft.CaretOffset);

        TextInputView scrollLeft = viewport.Update(Line("abcdef", 2), 3f, 1f, MeasureCharacters, out _);
        Assert.AreEqual(2, scrollLeft.Start);
        Assert.AreEqual(5, scrollLeft.End);
        Assert.AreEqual(0f, scrollLeft.CaretOffset);
    }

    [TestMethod]
    public void Update_OmitsCharacterThatCannotFit()
    {
        var viewport = new TextInputViewport();
        string text = "abcd";
        TextInputView view = viewport.Update(Line(text, text.Length), 2f, 1f,
            value => value.Sum(c => c == 'c' ? 3f : 1f), out _);

        Assert.AreEqual(3, view.Start);
        Assert.AreEqual(4, view.End);
        Assert.AreEqual(1f, view.CaretOffset);

        viewport.Reset();
        view = viewport.Update(Line("a", 0), 0f, 1f, MeasureCharacters, out _);
        Assert.AreEqual(0, view.Start);
        Assert.AreEqual(0, view.End);
    }

    [TestMethod]
    public void Update_ReusesMeasuredViewportUntilInputsChange()
    {
        var viewport = new TextInputViewport();
        int measureCount = 0;
        float Measure(string text)
        {
            measureCount++;
            return text.Length;
        }

        var layout = Line("abcdef", 6);
        TextInputView first = viewport.Update(layout, 3f, 1f, Measure, out bool recalculated);
        int initialMeasureCount = measureCount;
        TextInputView repeated = viewport.Update(layout, 3f, 1f, Measure, out recalculated);

        Assert.IsGreaterThan(0, initialMeasureCount);
        Assert.IsFalse(recalculated);
        Assert.AreEqual(initialMeasureCount, measureCount);
        Assert.AreEqual(first, repeated);

        viewport.Update(layout, 4f, 1f, Measure, out recalculated);
        Assert.IsTrue(recalculated);
        Assert.IsGreaterThan(initialMeasureCount, measureCount);
    }

    [TestMethod]
    public void CompletedEmojiFitsEvenIfItsNameWouldOverflow()
    {
        var viewport = new TextInputViewport();
        var line = Line("WWW:thinking:", 13);
        var view = viewport.Update(line, 4, 1, MeasureCharacters, out _);
        Assert.AreEqual(new TextInputView(0, 4, 4), view);
        Assert.AreEqual("WWW\uE000", Visible(line, view));
        Assert.AreEqual(10, line.LeftStep);
    }

    [TestMethod]
    public void EditingAnEmojiKeepsTheTwoSidesSeparate()
    {
        var line = Line(":thinking:", 9);
        var viewport = new TextInputViewport();
        float Width(string text) => ApplyEmoji(text).Length;
        var view = viewport.Update(line, 9, 1, Width, out _);
        Assert.AreEqual(new TextInputView(0, 9, 9), view);
        Assert.AreEqual(":thinking", Visible(line, view));
        Assert.AreEqual(10f, line.Measure(0, line.Length, Width));
    }

    [TestMethod]
    public void AdjacentEmojiCanBeTraversedOrReopenedForEditing()
    {
        var both = Line(":thinking::thinking:", 10);
        Assert.AreEqual(1, both.Caret);
        Assert.AreEqual(10, both.LeftStep);
        Assert.AreEqual(10, both.RightStep);

        var reopened = Line(":thinking:thinking:", 9);
        Assert.AreEqual(9, reopened.Caret);
        Assert.AreEqual(1, reopened.LeftStep);
        Assert.AreEqual(10, reopened.RightStep);
        Assert.AreEqual(":thinking\uE000", string.Concat(reopened.Runs.Select(r => r.Text)));
    }

    [TestMethod]
    public void CompositionKeepsItsOwnCaretAndStaysInOneRun()
    {
        var line = new TextInputLayout("A:thinking:", ":thinking:", ":thinking:", 3, ApplyEmoji);
        Assert.AreEqual(5, line.Caret);
        Assert.AreEqual(13, line.Length);
        Assert.AreEqual(new TextInputLayout.Run(2, ":thinking:", true), line.Runs.Single(r => r.IsComposition));
    }

    [TestMethod]
    public void BackspaceRefillsFromLeftUntilTheWholeLineFits()
    {
        var viewport = new TextInputViewport();
        string text = "abcdef";
        for (int n = text.Length; n >= 0; n--)
        {
            if (n < text.Length)
            {
                viewport.Refit();
                viewport.PreserveCaretOffset();
            }
            var line = Line(text[..n], n);
            var view = viewport.Update(line, 3, 1, MeasureCharacters, out _);
            Assert.AreEqual(text[Math.Max(0, n - 3)..n], Visible(line, view));
            Assert.AreEqual((float)Math.Min(n, 3), view.CaretOffset);
        }
    }

    [TestMethod]
    public void BackspaceKeepsCaretPositionWithHiddenTextOnBothSides()
    {
        var viewport = new TextInputViewport();
        viewport.Update(Line("abcdefgh", 5), 4, 1, MeasureCharacters, out _);
        var moved = viewport.Update(Line("abcdefgh", 3), 4, 1, MeasureCharacters, out _);
        Assert.AreEqual(new TextInputView(1, 5, 2), moved);
        viewport.Refit();
        viewport.PreserveCaretOffset();
        var line = Line("abdefgh", 2);
        var deleted = viewport.Update(line, 4, 1, MeasureCharacters, out _);
        Assert.AreEqual(new TextInputView(0, 4, 2), deleted);
        Assert.AreEqual("abde", Visible(line, deleted));
    }

    [TestMethod]
    public void CompletingAnEmojiRestoresHiddenTextWithoutChangingTheSource()
    {
        var viewport = new TextInputViewport();
        viewport.Update(Line("abc:think", 9), 4, 1, MeasureCharacters, out _);
        viewport.Refit();
        var line = Line("abc:thinking:", 13);
        var view = viewport.Update(line, 4, 1, MeasureCharacters, out _);
        Assert.AreEqual(new TextInputView(0, 4, 4), view);
        Assert.AreEqual("abc\uE000", Visible(line, view));
    }

    private static string Visible(TextInputLayout layout, TextInputView view)
        => string.Concat(layout.Runs.Select(run => run.Slice(view.Start, view.End)));

    private static TextInputLayout Line(string text, int caret)
    {
        return new(text[..caret], text[caret..], null, 0, ApplyEmoji);
    }

    private static string ApplyEmoji(string text)
        => text.Replace(":thinking:", "\uE000", StringComparison.Ordinal);

    private static float MeasureCharacters(string text) => text.Length;
}
