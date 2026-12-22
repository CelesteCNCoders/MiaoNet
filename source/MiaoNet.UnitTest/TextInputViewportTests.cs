using Celeste.Mod.MiaoNet;

namespace MiaoNet.UnitTest;

[TestClass]
public sealed class TextInputViewportTests
{
    [TestMethod]
    public void Update_ScrollsRightForCaretAndKeepsStartWhileCaretMovesLeft()
    {
        var viewport = new TextInputViewport();

        TextInputView endView = viewport.Update("abcdef", 6, 3f, 1f, MeasureCharacters, out bool recalculated);

        Assert.IsTrue(recalculated);
        Assert.AreEqual(3, endView.Start);
        Assert.AreEqual(6, endView.End);
        Assert.AreEqual(3f, endView.CaretOffset);

        TextInputView movingLeft = viewport.Update("abcdef", 5, 3f, 1f, MeasureCharacters, out recalculated);

        Assert.IsTrue(recalculated);
        Assert.AreEqual(3, movingLeft.Start);
        Assert.AreEqual(6, movingLeft.End);
        Assert.AreEqual(2f, movingLeft.CaretOffset);

        movingLeft = viewport.Update("abcdef", 3, 3f, 1f, MeasureCharacters, out _);
        Assert.AreEqual(3, movingLeft.Start);
        Assert.AreEqual(0f, movingLeft.CaretOffset);

        TextInputView scrollLeft = viewport.Update("abcdef", 2, 3f, 1f, MeasureCharacters, out _);
        Assert.AreEqual(2, scrollLeft.Start);
        Assert.AreEqual(5, scrollLeft.End);
        Assert.AreEqual(0f, scrollLeft.CaretOffset);
    }

    [TestMethod]
    public void Update_OmitsCharacterThatCannotFitAndClampsCaret()
    {
        var viewport = new TextInputViewport();
        string text = "abcd";
        TextInputView view = viewport.Update(text, 99, 2f, 1f,
            value => value.Sum(c => c == 'c' ? 3f : 1f), out _);

        Assert.AreEqual(3, view.Start);
        Assert.AreEqual(4, view.End);
        Assert.AreEqual(1f, view.CaretOffset);

        viewport.Invalidate();
        view = viewport.Update("a", 0, 0f, 1f, MeasureCharacters, out _);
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

        TextInputView first = viewport.Update("abcdef", 6, 3f, 1f, Measure, out bool recalculated);
        int initialMeasureCount = measureCount;
        TextInputView repeated = viewport.Update("abcdef", 6, 3f, 1f, Measure, out recalculated);

        Assert.IsGreaterThan(0, initialMeasureCount);
        Assert.IsFalse(recalculated);
        Assert.AreEqual(initialMeasureCount, measureCount);
        Assert.AreEqual(first, repeated);

        viewport.Update("abcdef", 6, 4f, 1f, Measure, out recalculated);
        Assert.IsTrue(recalculated);
        Assert.IsGreaterThan(initialMeasureCount, measureCount);
    }

    private static float MeasureCharacters(string text)
        => text.Length;
}
