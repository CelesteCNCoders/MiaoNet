namespace Celeste.Mod.MiaoNet;

internal sealed class TextBuffer
{
    private string text;

    public string Text => text;

    // unfortunately we need this
    public string TextBeforeCaret { get; private set; }

    public string TextAfterCaret { get; private set; }

    public event Action? TextChanged;
    public event Action? TextOrCaretChanged;

    public int CaretPosition { get; private set; }

    public TextBuffer(string text = "")
    {
        this.text = text;
        TextAfterCaret = "";
        TextBeforeCaret = text;
        CaretPosition = text.Length;
    }

    private bool SetCaretPositionAndClamp(int newPosition)
    {
        int oldPos = CaretPosition;
        CaretPosition = Math.Clamp(newPosition, 0, Text.Length);
        UpdateTextBeforeAfterCaret();
        TextOrCaretChanged?.Invoke();
        return oldPos != CaretPosition;
    }

    private void SetTextAndCaret(string newText, int newCaretPosition)
    {
        text = newText;
        CaretPosition = Math.Clamp(newCaretPosition, 0, text.Length);
        UpdateTextBeforeAfterCaret();
        TextChanged?.Invoke();
        TextOrCaretChanged?.Invoke();
    }

    private void UpdateTextBeforeAfterCaret()
    {
        TextBeforeCaret = Text[..CaretPosition];
        TextAfterCaret = Text[CaretPosition..];
    }

    public bool MoveCaretToHome()
        => SetCaretPositionAndClamp(0);

    public bool MoveCaretToEnd()
        => SetCaretPositionAndClamp(Text.Length);

    public bool MoveCaretForward()
        => SetCaretPositionAndClamp(CaretPosition + 1);

    public bool MoveCaretForward(int amount)
        => SetCaretPositionAndClamp(CaretPosition + amount);

    public bool MoveCaretBackward()
        => SetCaretPositionAndClamp(CaretPosition - 1);

    public bool MoveCaretBackward(int amount)
        => SetCaretPositionAndClamp(CaretPosition - amount);

    public bool Backspace()
    {
        if (CaretPosition > 0)
        {
            string newText = string.Concat(Text.AsSpan(0, CaretPosition - 1), Text.AsSpan(CaretPosition));
            SetTextAndCaret(newText, CaretPosition - 1);
            return true;
        }
        return false;
    }

    public bool Delete()
    {
        if (CaretPosition < Text.Length)
        {
            string newText = string.Concat(Text.AsSpan(0, CaretPosition), Text.AsSpan(CaretPosition + 1));
            SetTextAndCaret(newText, CaretPosition);
            return true;
        }
        return false;
    }

    public void ReplaceRange(int start, int length, string text, int caretPosition)
    {
        SetTextAndCaret(string.Concat(Text.AsSpan(0, start), text, Text.AsSpan(start + length)), caretPosition);
    }

    public void Clear()
    {
        SetTextAndCaret(string.Empty, 0);
    }

    public void InputChar(char chr)
    {
        string newText = string.Concat(Text.AsSpan(0, CaretPosition), [chr], Text.AsSpan(CaretPosition));
        SetTextAndCaret(newText, CaretPosition + 1);
    }

    public void InputString(string text)
    {
        string newText = string.Concat(Text.AsSpan(0, CaretPosition), text, Text.AsSpan(CaretPosition));
        SetTextAndCaret(newText, CaretPosition + text.Length);
    }

    public void SetText(string text)
    {
        SetTextAndCaret(text, text.Length);
    }
}
