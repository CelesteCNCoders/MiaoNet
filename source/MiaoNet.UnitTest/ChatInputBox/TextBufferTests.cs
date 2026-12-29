using Celeste.Mod.MiaoNet;

namespace MiaoNet.UnitTest;

[TestClass]
public sealed class TextBufferTests
{
    [TestMethod]
    public void Constructor_InitializesCaretAtEnd()
    {
        // | (empty text)
        AssertState(new TextBuffer(), "", 0);
        // hello|
        AssertState(new TextBuffer("hello"), "hello", 5);
    }

    [TestMethod]
    public void MoveCaret_ClampsAtTextBoundariesAndReportsChanges()
    {
        var buffer = new TextBuffer("abcd");

        // abcd| -> |abcd
        Assert.IsTrue(buffer.MoveCaretToHome());
        // |abcd
        AssertState(buffer, "abcd", 0);
        // |abcd
        Assert.IsFalse(buffer.MoveCaretToHome());

        // |abcd -> a|bcd
        Assert.IsTrue(buffer.MoveCaretForward());
        // a|bcd
        AssertState(buffer, "abcd", 1);
        // a|bcd -> abc|d
        Assert.IsTrue(buffer.MoveCaretForward(2));
        // abc|d
        AssertState(buffer, "abcd", 3);
        // abc|d -> abcd| (clamped)
        Assert.IsTrue(buffer.MoveCaretForward(10));
        // abcd|
        AssertState(buffer, "abcd", 4);
        // abcd|
        Assert.IsFalse(buffer.MoveCaretForward());

        // abcd| -> abc|d
        Assert.IsTrue(buffer.MoveCaretBackward());
        // abc|d
        AssertState(buffer, "abcd", 3);
        // abc|d -> |abcd (clamped)
        Assert.IsTrue(buffer.MoveCaretBackward(10));
        // |abcd
        AssertState(buffer, "abcd", 0);
        // |abcd
        Assert.IsFalse(buffer.MoveCaretBackward());

        // |abcd -> abcd|
        Assert.IsTrue(buffer.MoveCaretToEnd());
        // abcd|
        AssertState(buffer, "abcd", 4);
        // abcd|
        Assert.IsFalse(buffer.MoveCaretToEnd());
    }

    [TestMethod]
    public void BackspaceAndDelete_RemoveAdjacentCharacters()
    {
        var buffer = new TextBuffer("abcdef");
        // abcdef| -> abc|def
        Assert.IsTrue(buffer.MoveCaretBackward(3));

        // abc|def -> ab|def
        Assert.IsTrue(buffer.Backspace());
        // ab|def
        AssertState(buffer, "abdef", 2);
        // ab|def -> ab|ef
        Assert.IsTrue(buffer.Delete());
        // ab|ef
        AssertState(buffer, "abef", 2);

        // ab|ef -> |abef
        Assert.IsTrue(buffer.MoveCaretToHome());
        // |abef
        Assert.IsFalse(buffer.Backspace());
        // |abef
        AssertState(buffer, "abef", 0);

        // |abef -> abef|
        Assert.IsTrue(buffer.MoveCaretToEnd());
        // abef|
        Assert.IsFalse(buffer.Delete());
        // abef|
        AssertState(buffer, "abef", 4);
        // abef| -> abe|
        Assert.IsTrue(buffer.Backspace());
        // abe|
        AssertState(buffer, "abe", 3);
    }

    [TestMethod]
    public void InputCharAndString_InsertAtCaret()
    {
        var buffer = new TextBuffer("ac");
        // ac| -> a|c
        Assert.IsTrue(buffer.MoveCaretBackward());

        buffer.InputChar('b');
        // ab|c
        AssertState(buffer, "abc", 2);
        buffer.InputString("XY");
        // abXY|c
        AssertState(buffer, "abXYc", 4);
        // abXY|c -> abXYc|
        Assert.IsTrue(buffer.MoveCaretToEnd());
        buffer.InputChar('!');
        // abXYc!|
        AssertState(buffer, "abXYc!", 6);
    }

    [TestMethod]
    public void ReplaceRange_ReplacesTextAndClampsCaret()
    {
        var buffer = new TextBuffer("abcdef");

        buffer.ReplaceRange(1, 3, "XY", 2);
        // aX|Yef
        AssertState(buffer, "aXYef", 2);
        buffer.ReplaceRange(1, 2, "", 10);
        // aef| (requested position clamps to the end)
        AssertState(buffer, "aef", 3);
        buffer.ReplaceRange(0, 1, "", -1);
        // |ef (requested position clamps to the start)
        AssertState(buffer, "ef", 0);
    }

    [TestMethod]
    public void ClearAndSetText_ResetCaretAndSlices()
    {
        var buffer = new TextBuffer("abc");
        // abc| -> a|bc
        Assert.IsTrue(buffer.MoveCaretBackward(2));
        buffer.Clear();
        // |
        AssertState(buffer, "", 0);

        buffer.SetText("new");
        // new|
        AssertState(buffer, "new", 3);
        buffer.SetText("");
        // |
        AssertState(buffer, "", 0);
        buffer.Clear();
        // |
        AssertState(buffer, "", 0);
    }

    [TestMethod]
    public void FailedDeletion_DoesNotRaiseTextChanged()
    {
        var buffer = new TextBuffer();
        int textChangedCount = 0;
        buffer.TextChanged += () => textChangedCount++;

        // |
        Assert.IsFalse(buffer.Backspace());
        // |
        Assert.IsFalse(buffer.Delete());
        // | (no text change)
        Assert.AreEqual(0, textChangedCount);
        // |
        AssertState(buffer, "", 0);
    }

    [TestMethod]
    public void ChangeEvents_ObserveSynchronizedTextAndCaret()
    {
        var buffer = new TextBuffer("abc");
        int textChangedCount = 0;
        int textOrCaretChangedCount = 0;
        buffer.TextChanged += () =>
        {
            textChangedCount++;
            AssertSynchronized(buffer);
        };
        buffer.TextOrCaretChanged += () =>
        {
            textOrCaretChangedCount++;
            AssertSynchronized(buffer);
        };

        // abc| -> ab|
        Assert.IsTrue(buffer.Backspace());
        // ab|
        AssertState(buffer, "ab", 2);
        buffer.MoveCaretToHome();
        // |ab
        AssertState(buffer, "ab", 0);
        buffer.InputChar('x');
        // x|ab
        AssertState(buffer, "xab", 1);
        buffer.InputString("yz");
        // xyz|ab
        AssertState(buffer, "xyzab", 3);
        buffer.Delete();
        // xyz|b
        AssertState(buffer, "xyzb", 3);
        buffer.ReplaceRange(0, 1, "q", 1);
        // q|yzb
        AssertState(buffer, "qyzb", 1);
        buffer.Clear();
        // |
        AssertState(buffer, "", 0);
        buffer.SetText("end");
        // end|
        AssertState(buffer, "end", 3);

        // end|
        Assert.AreEqual(7, textChangedCount);
        // end|
        Assert.AreEqual(8, textOrCaretChangedCount);
    }

    private static void AssertState(TextBuffer buffer, string expectedText, int expectedCaret)
    {
        // Call-site comments show the expected text with | at expectedCaret
        Assert.AreEqual(expectedText, buffer.Text);
        // | must be at expectedCaret
        Assert.AreEqual(expectedCaret, buffer.CaretPosition);
        // Check both slices around |
        AssertSynchronized(buffer);
    }

    private static void AssertSynchronized(TextBuffer buffer)
    {
        // | is within the text bounds
        Assert.IsTrue(buffer.CaretPosition >= 0 && buffer.CaretPosition <= buffer.Text.Length);
        // Text before |
        Assert.AreEqual(buffer.Text[..buffer.CaretPosition], buffer.TextBeforeCaret);
        // Text after |
        Assert.AreEqual(buffer.Text[buffer.CaretPosition..], buffer.TextAfterCaret);
    }
}
