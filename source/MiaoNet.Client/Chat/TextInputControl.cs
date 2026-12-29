using Microsoft.Xna.Framework.Input;

namespace Celeste.Mod.MiaoNet;

internal sealed class TextInputControl
{
    public const float CaretBlinkInterval = 0.5f;

    private static readonly VirtualButton leftButton;
    private static readonly VirtualButton rightButton;
    private static readonly Func<string, float> measureTextWidth = static text => MiaoNetFont.Measure(text).X;

    private readonly TextBuffer buffer = new();
    private readonly TextInputViewport viewport = new();
    private readonly List<VisibleTextSegment> visibleSegments = new(3);
    private bool showCaret = true;
    private float caretTimer = CaretBlinkInterval;
    private string? imeEditingText;
    private int imeEditingStart;
    private bool active;
    private bool inputPaused;
    private TextInputLayout? layout;

    private TextInputLayout Layout => layout ??= new(
        buffer.TextBeforeCaret, buffer.TextAfterCaret, imeEditingText, imeEditingStart, Emoji.Apply);

    public string Text => buffer.Text;
    public string TextBeforeCaret => buffer.TextBeforeCaret;
    public string TextAfterCaret => buffer.TextAfterCaret;
    public int CaretPosition => buffer.CaretPosition;
    public bool IsInputPaused => inputPaused;
    public bool HasImeComposition => !string.IsNullOrEmpty(imeEditingText);
    public float CaretOffset { get; private set; }

    public event Action? TextChanged;
    public event Action? TextOrCaretChanged;

    public int MaxTextLength { get; set; } = 64;

    static TextInputControl()
    {
        leftButton = new(new Binding() { Keyboard = [Keys.Left] }, Input.Gamepad, 0f, 0.4f);
        leftButton.SetRepeat(0.4f, 0.05f);

        rightButton = new(new Binding() { Keyboard = [Keys.Right] }, Input.Gamepad, 0f, 0.4f);
        rightButton.SetRepeat(0.4f, 0.05f);
    }

    public TextInputControl()
    {
        buffer.TextChanged += () =>
        {
            layout = null;
            viewport.Refit();
            TextChanged?.Invoke();
        };
        buffer.TextOrCaretChanged += () =>
        {
            layout = null;
            TextOrCaretChanged?.Invoke();
        };
    }

    public void Activate()
    {
        if (active)
            return;
        active = true;
        inputPaused = false;
        TextInput.OnInput += OnCharInput;
        TextInputEXT.TextEditing += OnTextEditing;
    }

    public void Deactivate()
    {
        if (active && !inputPaused)
        {
            TextInput.OnInput -= OnCharInput;
            TextInputEXT.TextEditing -= OnTextEditing;
        }
        active = false;
        inputPaused = false;
        SetImeEditingText(null, 0);
    }

    public void Clear()
    {
        buffer.Clear();
        viewport.Reset();
        SetAlwaysShowCaretTimer();
    }

    public void SetInputPaused(bool paused)
    {
        if (!active || inputPaused == paused)
            return;

        inputPaused = paused;
        if (paused)
        {
            TextInput.OnInput -= OnCharInput;
            TextInputEXT.TextEditing -= OnTextEditing;
            SetImeEditingText(null, 0);
        }
        else
        {
            TextInput.OnInput += OnCharInput;
            TextInputEXT.TextEditing += OnTextEditing;
            SetAlwaysShowCaretTimer();
        }
    }

    public void SetText(string text)
    {
        buffer.SetText(text);
        viewport.Reset();
        SetAlwaysShowCaretTimer();
    }

    public void ReplaceRange(int start, int length, string text, int caretPosition)
    {
        buffer.ReplaceRange(start, length, text, caretPosition);
        SetAlwaysShowCaretTimer();
    }

    public void Update(bool allowCaretMovement)
    {
        if (inputPaused)
            return;

        if (allowCaretMovement && rightButton.Pressed)
        {
            rightButton.ConsumePress();
            if (buffer.MoveCaretForward(Layout.RightStep))
                SetAlwaysShowCaretTimer();
        }
        else if (allowCaretMovement && leftButton.Pressed)
        {
            leftButton.ConsumePress();
            if (buffer.MoveCaretBackward(Layout.LeftStep))
                SetAlwaysShowCaretTimer();
        }

        bool ctrlPressing = MInput.Keyboard.Check(Keys.LeftControl) ||
            MInput.Keyboard.Check(Keys.RightControl);

        if (MInput.Keyboard.Pressed(Keys.V) && ctrlPressing)
        {
            string text = TextInput.GetClipboardText();
            string textNoControl = new(text.Where(c => !char.IsControl(c)).ToArray());
            int available = Math.Max(0, MaxTextLength - Text.Length);
            if (textNoControl.Length > available)
                textNoControl = textNoControl[..available];

            if (!string.IsNullOrEmpty(textNoControl))
                buffer.InputString(textNoControl);
        }

        if (caretTimer > 0f)
        {
            caretTimer -= Engine.RawDeltaTime;
        }
        else
        {
            caretTimer = CaretBlinkInterval;
            showCaret = !showCaret;
        }
    }

    private void OnCharInput(char chr)
    {
        bool operated = false;
        if (char.IsControl(chr))
        {
            switch (chr)
            {
            case (char)8:
                operated = buffer.Backspace();
                if (operated)
                    viewport.PreserveCaretOffset();
                break;
            case (char)2: operated = buffer.MoveCaretToHome(); break;
            case (char)3: operated = buffer.MoveCaretToEnd(); break;
            case (char)127: operated = buffer.Delete(); break;
            }
        }
        else if (MiaoNetFont.CanRender(chr) && Text.Length < MaxTextLength)
        {
            // TODO need we support surrogate pair?
            buffer.InputChar(chr);
            operated = true;
        }

        if (operated)
            SetAlwaysShowCaretTimer();
    }

    private void OnTextEditing(string? text, int start, int length)
    {
        SetImeEditingText(text, start);
    }

    private void SetImeEditingText(string? text, int start)
    {
        if (imeEditingText == text && imeEditingStart == start)
            return;
        if (imeEditingText != text)
            viewport.Refit();
        imeEditingText = text;
        imeEditingStart = start;
        layout = null;
    }

    private void SetAlwaysShowCaretTimer()
    {
        showCaret = true;
        caretTimer = CaretBlinkInterval;
    }

    public void Render(float scale, Rectangle bounds)
    {
        Vector2 fontScale = Vector2.One * scale;
        float lineHeight = MiaoNetFont.ENZhsLineHeight * scale;
        Vector2 textBaseLoc = new(bounds.Left, bounds.Bottom);
        TextInputView visible = viewport.Update(
            Layout, bounds.Width, scale, measureTextWidth, out bool recalculated);
        if (recalculated)
            UpdateVisibleSegments(visible, scale);

        Vector2 pos = textBaseLoc;
        foreach (VisibleTextSegment segment in visibleSegments)
        {
            MiaoNetFont.Draw(segment.Text, pos, Vector2.UnitY, fontScale, segment.Color);
            pos.X += segment.Width;
        }
        CaretOffset = visible.CaretOffset;

        if (showCaret && active && !inputPaused)
        {
            Vector2 fromLoc = textBaseLoc + new Vector2(CaretOffset, 0f);
            Vector2 toLoc = fromLoc - new Vector2(0f, lineHeight);
            Draw.Line(fromLoc, toLoc, Color.White, 2f);
        }

        Vector2 view = new(Engine.ViewWidth, Engine.ViewHeight);
        float xScale = view.X / Engine.Width;
        float yScale = view.Y / Engine.Height;
        Vector2 viewPos = new Vector2(Engine.Viewport.X, Engine.Viewport.Y) +
            new Vector2((textBaseLoc.X + CaretOffset) * xScale, bounds.Top * yScale);
        Rectangle finalRect = new Rectangle(
            (int)viewPos.X,
            (int)viewPos.Y,
            1,
            (int)(bounds.Height * yScale)
        );
        // Known issue: with only a few pinyin letters typed, the candidate window covers
        // the input row, and it only avoids it once more input arrives. A plain SDL2-only
        // project shows the same thing, so this is probably an SDL2-side issue.
        TextInputEXT.SetInputRectangle(finalRect);
    }

    private void UpdateVisibleSegments(TextInputView visible, float scale)
    {
        visibleSegments.Clear();
        foreach (var run in Layout.Runs)
        {
            string text = run.Slice(visible.Start, visible.End);
            if (text.Length == 0)
                continue;
            Color color = run.IsComposition ? Color.Gray : Color.White;
            visibleSegments.Add(new VisibleTextSegment(text, color, measureTextWidth(text) * scale));
        }
    }

    private readonly record struct VisibleTextSegment(string Text, Color Color, float Width);
}
