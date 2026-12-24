using System.Diagnostics.CodeAnalysis;
using Microsoft.Xna.Framework.Input;

namespace Celeste.Mod.MiaoNet;

internal sealed class ChatInputBox
{
    public const float CaretBlinkInterval = 0.5f;

    private readonly ChatCompletionProvider completionProvider;

    private readonly TextBuffer buffer;
    private List<Completion>? completions;

    private bool showCaret = true;
    private float caretTimer = CaretBlinkInterval;

    private static readonly VirtualButton leftButton;
    private static readonly VirtualButton rightButton;
    private static readonly VirtualButton upButton;
    private static readonly VirtualButton downButton;

    private string? imeEditingText = null;
    private int imeEditingStart = 0;
    private int imeEditingLength = 0;

    private int selectedCompletionIndex = -1;

    private bool suppressCompletions;
    private bool active;
    private bool inputPaused;

    public string Text => buffer.Text;

    public event Action? EmptyTabPressed;

    [MemberNotNullWhen(true, nameof(completions))]
    public bool HasCompletions => completions is { Count: > 0 };

    public int MaxTextLength { get; set; } = 64;

    static ChatInputBox()
    {
        leftButton = new(new Binding() { Keyboard = [Keys.Left] }, Input.Gamepad, 0f, 0.4f);
        leftButton.SetRepeat(0.4f, 0.05f);

        rightButton = new(new Binding() { Keyboard = [Keys.Right] }, Input.Gamepad, 0f, 0.4f);
        rightButton.SetRepeat(0.4f, 0.05f);

        upButton = new(new Binding() { Keyboard = [Keys.Up] }, Input.Gamepad, 0f, 0.4f);
        upButton.SetRepeat(0.4f, 0.05f);

        downButton = new(new Binding() { Keyboard = [Keys.Down] }, Input.Gamepad, 0f, 0.4f);
        downButton.SetRepeat(0.4f, 0.05f);
    }

    public ChatInputBox(ChatCompletionProvider completionProvider)
    {
        this.completionProvider = completionProvider;

        buffer = new();
        buffer.TextOrCaretChanged += OnTextOrCaretChanged;
    }

    private void OnTextOrCaretChanged()
    {
        if (suppressCompletions)
        {
            suppressCompletions = false;
            completions = null;
            selectedCompletionIndex = -1;
            return;
        }
        completions = completionProvider.GetCompletions(buffer.TextBeforeCaret)?.ToList();
        selectedCompletionIndex = -1;
    }

    public void Activate()
    {
        if (active)
            return;
        active = true;
        inputPaused = false;
        TextInput.OnInput += OnCharInput;
        TextInputEXT.TextEditing += TextInputEXT_TextEditing;
    }

    public void Deactivate()
    {
        if (active && !inputPaused)
        {
            TextInput.OnInput -= OnCharInput;
            TextInputEXT.TextEditing -= TextInputEXT_TextEditing;
        }
        active = false;
        inputPaused = false;
        imeEditingText = null;
        buffer.Clear();
        selectedCompletionIndex = -1;
    }

    public void SetInputPaused(bool paused)
    {
        if (!active || inputPaused == paused)
            return;

        inputPaused = paused;
        if (paused)
        {
            TextInput.OnInput -= OnCharInput;
            TextInputEXT.TextEditing -= TextInputEXT_TextEditing;
            imeEditingText = null;
        }
        else
        {
            TextInput.OnInput += OnCharInput;
            TextInputEXT.TextEditing += TextInputEXT_TextEditing;
            SetAlwaysShowCaretTimer();
        }
    }

    public void SetText(string text)
    {
        buffer.SetText(text);
        SetAlwaysShowCaretTimer();
    }

    public void Update()
    {
        if (inputPaused)
            return;

        if (!MInput.Keyboard.CurrentState.IsKeyDown(Keys.LeftShift) &&
            !MInput.Keyboard.CurrentState.IsKeyDown(Keys.RightShift) &&
            rightButton.Pressed)
        {
            rightButton.ConsumePress();
            if (buffer.MoveCaretForward())
                SetAlwaysShowCaretTimer();
        }
        else if (!MInput.Keyboard.CurrentState.IsKeyDown(Keys.LeftShift) &&
                 !MInput.Keyboard.CurrentState.IsKeyDown(Keys.RightShift) &&
                 leftButton.Pressed)
        {
            leftButton.ConsumePress();
            if (buffer.MoveCaretBackward())
                SetAlwaysShowCaretTimer();
        }
        else if (upButton.Pressed)
        {
            if (HasCompletions)
            {
                upButton.ConsumePress();
                if (selectedCompletionIndex == -1)
                {
                    selectedCompletionIndex = completions.Count - 1;
                }
                else
                {
                    selectedCompletionIndex--;
                    if (selectedCompletionIndex == -1)
                        selectedCompletionIndex = completions.Count - 1;
                }
            }
        }
        else if (downButton.Pressed)
        {
            if (HasCompletions)
            {
                downButton.ConsumePress();
                if (selectedCompletionIndex == -1)
                {
                    selectedCompletionIndex = 0;
                }
                else
                {
                    selectedCompletionIndex++;
                    selectedCompletionIndex %= completions.Count;
                }
            }
        }
        else if (MInput.Keyboard.Pressed(Keys.Tab))
        {
            if (Text.Length == 0 && !HasCompletions && string.IsNullOrEmpty(imeEditingText)
                && !MInput.Keyboard.Check(Keys.LeftShift) && !MInput.Keyboard.Check(Keys.RightShift))
            {
                EmptyTabPressed?.Invoke();
            }
            else if (HasCompletions && (completions.Count == 1 || selectedCompletionIndex != -1))
            {
                Completion selected = completions[selectedCompletionIndex == -1 ? 0 : selectedCompletionIndex];
                bool keepMenuClosed = selected.ShouldCloseMenu || !buffer.TextAfterCaret.All(char.IsWhiteSpace);
                if (keepMenuClosed)
                    SetSuppressCompletions();
                buffer.DoCompletion(selected.Remove, selected.Content, selected.Separator, MaxTextLength);
            }
        }

        bool ctrlPressing = MInput.Keyboard.Check(Keys.LeftControl) ||
            MInput.Keyboard.Check(Keys.RightControl);

        if (MInput.Keyboard.Pressed(Keys.V) && ctrlPressing)
        {
            string text = TextInput.GetClipboardText();
            string textNoControl = new string(text.Where(c => !char.IsControl(c)).ToArray());

            if (Text.Length + textNoControl.Length > MaxTextLength)
                textNoControl = textNoControl[..(MaxTextLength - Text.Length)];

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
            case (char)8: operated = buffer.Backspace(); break; // backspace
            case (char)2: operated = buffer.MoveCaretToHome(); break; // home
            case (char)3: operated = buffer.MoveCaretToEnd(); break; // end
            case (char)127: operated = buffer.Delete(); break; // delete
            }

        }
        else
        {
            // TODO need we support surrogate pair?

            if (MiaoNetFont.CanRender(chr) && Text.Length < MaxTextLength)
            {
                buffer.InputChar(chr);
                operated = true;
            }
        }
        if (operated)
            SetAlwaysShowCaretTimer();
    }

    private void TextInputEXT_TextEditing(string? text, int start, int length)
    {
        imeEditingText = text;
        imeEditingStart = start;
        imeEditingLength = length;
    }

    private void SetAlwaysShowCaretTimer()
    {
        showCaret = true;
        caretTimer = CaretBlinkInterval;
    }

    // any better ways?
    public void SetSuppressCompletions()
    {
        suppressCompletions = true;
    }

    public void Render(float scale, string? prefix, Color prefixColor)
    {
        const float Margin = 16f;
        const float Padding = 8f;

        Vector2 baseLoc = new Vector2(Margin, Engine.Height - Margin);
        Vector2 textBaseLoc = baseLoc + new Vector2(Padding, -Padding);

        Vector2 fontScale = Vector2.One * scale;
        float lineHeight = MiaoNetFont.ENZhsLineHeight * scale;
        float height = lineHeight + 2 * Padding;
        Vector2 backgroundPos = baseLoc - Vector2.UnitY * height;
        MiaoNetBlur.DrawBackgroundRect(
            backgroundPos.X, backgroundPos.Y,
            Engine.Width - 2 * Margin, height,
            Color.Black * (0x7f / 255f)
        );

        if (!string.IsNullOrEmpty(prefix))
        {
            MiaoNetFont.Draw(prefix, textBaseLoc, Vector2.UnitY, fontScale, prefixColor);
            textBaseLoc.X += MiaoNetFont.Measure(prefix).X * scale + Padding;
        }

        Vector2 pos = textBaseLoc;
        Vector2 sizeBeforeCaret = MiaoNetFont.Measure(buffer.TextBeforeCaret) * scale;
        MiaoNetFont.Draw(buffer.TextBeforeCaret, pos, Vector2.UnitY, fontScale, Color.White);
        pos.X += sizeBeforeCaret.X;

        Vector2 sizeImeEditing = Vector2.Zero;
        if (imeEditingText is not null)
        {
            sizeImeEditing = MiaoNetFont.Measure(imeEditingText) * scale;
            MiaoNetFont.Draw(imeEditingText, pos, Vector2.UnitY, fontScale, Color.Gray);
            pos.X += sizeImeEditing.X;
        }
        MiaoNetFont.Draw(buffer.TextAfterCaret, pos, Vector2.UnitY, fontScale, Color.White);

        if (showCaret && !inputPaused)
        {
            float width = sizeBeforeCaret.X;
            if (imeEditingText is not null)
            {
                Vector2 sizeBeforeImeStart = MiaoNetFont.Measure(imeEditingText.Substring(0, Math.Min(imeEditingStart, imeEditingText.Length))) * scale;
                width += sizeBeforeImeStart.X;
            }

            Vector2 fromLoc = textBaseLoc + new Vector2(width, 0f);
            Vector2 toLoc = fromLoc - new Vector2(0f, lineHeight);

            Draw.Line(fromLoc, toLoc, Color.White, 2f);
        }

        {
            Vector2 view = new(Engine.ViewWidth, Engine.ViewHeight);
            float xScale = view.X / Engine.Width;
            float yScale = view.Y / Engine.Height;
            Vector2 viewPos = new Vector2(Engine.Viewport.X, Engine.Viewport.Y) +
                new Vector2((textBaseLoc.X + sizeBeforeCaret.X) * xScale, (baseLoc.Y - height) * yScale);
            Rectangle finalRect = new Rectangle(
                (int)viewPos.X,
                (int)viewPos.Y,
                Math.Max(1, (int)(sizeImeEditing.X * xScale)),
                (int)(height * yScale)
            );
            // Known issue: with only a few pinyin letters typed, the candidate window covers
            // the input row, and it only avoids it once more input arrives. A plain SDL2-only
            // project shows the same thing, so this is probably an SDL2-side issue.
            TextInputEXT.SetInputRectangle(finalRect);
        }

        /*
         *  +--------------------------------------------------+  <- HollowRect: 1px white border
         *  |  ==============================================  |  <- top highlight, 1px, inset 8px per side
         *  |                                                  |
         *  |  +--------------------------------------------+  |  <- selected row fill (inset 4px x, 2px y)
         *  |  #  completion i (selected)                   |  |     # = 2px accent bar, inset 2px vertically
         *  |  ----------------------------------------------  |  <- 1px separator above unselected rows
         *  |    completion i + 1                              |
         *  |    completion i + 2                              |
         *  |                                                  |
         *  +--------------------------------------------------+
         *  ^ 2px accent bar along the left edge, from cY + 1 to cY + cH - 1
         *  A black shadow rect offset by (+2, +3) sits behind the panel.
         */
        if (!inputPaused && HasCompletions)
        {
            const float CompletionsPaddingX = 12f;
            const float CompletionsPaddingY = 4f;
            const float CompletionsRowPaddingY = 4f;
            Vector2 cBaseLoc = textBaseLoc + new Vector2(sizeBeforeCaret.X, -lineHeight - Padding);
            float width = 0f;
            float rowHeight = lineHeight + 2 * CompletionsRowPaddingY;
            float totalHeight = rowHeight * completions.Count;
            foreach (var item in completions)
            {
                Vector2 size = MiaoNetFont.Measure(item.Display) * scale;
                width = Math.Max(width, size.X);
            }
            float cX = cBaseLoc.X;
            float cY = cBaseLoc.Y - totalHeight - CompletionsPaddingY * 2f;
            float cW = width + CompletionsPaddingX * 2f;
            float cH = totalHeight + CompletionsPaddingY * 2f;
            Color accentColor = new Color(120, 192, 255);

            Draw.Rect(cX + 2f, cY + 3f, cW, cH, Color.Black * 0.28f);
            MiaoNetBlur.DrawBackgroundRect(cX, cY, cW, cH, new Color(8, 12, 20) * 0.78f);
            Draw.Rect(cX + 8f, cY + 1f, cW - 16f, 1f, Color.White * 0.14f);
            Draw.HollowRect(cX, cY, cW, cH, Color.White * 0.11f);
            Draw.Rect(cX, cY + 1f, 2f, cH - 2f, accentColor * 0.9f);

            float textX = cX + CompletionsPaddingX;
            for (int i = completions.Count - 1; i >= 0; i--)
            {
                float rowTop = cY + CompletionsPaddingY + i * rowHeight;
                float baseline = rowTop + (rowHeight + lineHeight) * 0.5f;
                bool selected = i == selectedCompletionIndex;
                Color c = selected ? Color.White : Color.White * 0.76f;
                if (selected)
                {
                    float sX = cX + 4f;
                    float sY = rowTop + 2f;
                    float sW = cW - 8f;
                    float sH = rowHeight - 4f;
                    Draw.Rect(sX, sY, sW, sH, accentColor * 0.18f);
                    Draw.Rect(sX, sY + 2f, 2f, sH - 4f, accentColor);
                }
                else if (i > 0)
                {
                    Draw.Rect(textX, rowTop, cW - CompletionsPaddingX * 2f, 1f, Color.White * 0.03f);
                }
                MiaoNetFont.Draw(completions[i].Display, new Vector2(textX, baseline), Vector2.UnitY, fontScale, c);
            }
        }
    }
}
