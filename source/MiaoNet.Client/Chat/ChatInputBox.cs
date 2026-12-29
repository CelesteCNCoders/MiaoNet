using System.Diagnostics.CodeAnalysis;
using Microsoft.Xna.Framework.Input;

namespace Celeste.Mod.MiaoNet;

internal sealed class ChatInputBox
{
    private readonly ChatUIConfig config;
    private readonly ChatCompletionProvider completionProvider;
    private readonly TextInputControl inputControl = new();
    private List<Completion>? completions;

    private static readonly VirtualButton upButton;
    private static readonly VirtualButton downButton;

    private int selectedCompletionIndex = -1;

    private bool suppressCompletions;

    public string Text => inputControl.Text;

    public event Action? EmptyTabPressed;

    [MemberNotNullWhen(true, nameof(completions))]
    public bool HasCompletions => completions is { Count: > 0 };

    public int MaxTextLength
    {
        get => inputControl.MaxTextLength;
        set => inputControl.MaxTextLength = value;
    }

    static ChatInputBox()
    {
        upButton = new(new Binding() { Keyboard = [Keys.Up] }, Input.Gamepad, 0f, 0.4f);
        upButton.SetRepeat(0.4f, 0.05f);

        downButton = new(new Binding() { Keyboard = [Keys.Down] }, Input.Gamepad, 0f, 0.4f);
        downButton.SetRepeat(0.4f, 0.05f);
    }

    public ChatInputBox(ChatCompletionProvider completionProvider, ChatUIConfig config)
    {
        this.completionProvider = completionProvider;
        this.config = config;
        inputControl.TextOrCaretChanged += OnTextOrCaretChanged;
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
        completions = completionProvider.GetCompletions(inputControl.TextBeforeCaret)?.ToList();
        selectedCompletionIndex = -1;
    }

    public void Activate()
    {
        inputControl.Activate();
    }

    public void Deactivate()
    {
        inputControl.Deactivate();
        inputControl.Clear();
        selectedCompletionIndex = -1;
    }

    public void SetInputPaused(bool paused)
    {
        inputControl.SetInputPaused(paused);
    }

    public void SetText(string text)
    {
        inputControl.SetText(text);
    }

    public void Update()
    {
        if (inputControl.IsInputPaused)
            return;

        if (upButton.Pressed)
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
            if (Text.Length == 0 && !HasCompletions && !inputControl.HasImeComposition
                && !MInput.Keyboard.Check(Keys.LeftShift) && !MInput.Keyboard.Check(Keys.RightShift))
            {
                EmptyTabPressed?.Invoke();
            }
            else if (HasCompletions && (completions.Count == 1 || selectedCompletionIndex != -1))
            {
                Completion selected = completions[selectedCompletionIndex == -1 ? 0 : selectedCompletionIndex];
                bool keepMenuClosed = selected.ShouldCloseMenu || !inputControl.TextAfterCaret.All(char.IsWhiteSpace);
                if (keepMenuClosed)
                    SetSuppressCompletions();
                ApplyCompletion(selected);
            }
        }

        bool shiftPressed = MInput.Keyboard.CurrentState.IsKeyDown(Keys.LeftShift) ||
            MInput.Keyboard.CurrentState.IsKeyDown(Keys.RightShift);
        inputControl.Update(allowCaretMovement: !shiftPressed);
    }

    private void ApplyCompletion(Completion completion)
    {
        string afterCaret = inputControl.TextAfterCaret;
        bool sameSeparator = afterCaret.Length > 0 && afterCaret[0] == completion.Separator;
        bool whitespaceSeparator = afterCaret.Length > 0 &&
            char.IsWhiteSpace(completion.Separator) && char.IsWhiteSpace(afterCaret[0]);
        bool separatorExists = sameSeparator || whitespaceSeparator;

        string inserted = separatorExists ? completion.Content : completion.Content + completion.Separator;
        int available = Math.Max(0, MaxTextLength - (Text.Length - completion.Remove));
        if (inserted.Length > available)
            inserted = inserted[..available];

        int start = inputControl.CaretPosition - completion.Remove;
        int caretPosition = start + inserted.Length + (separatorExists ? 1 : 0);
        inputControl.ReplaceRange(start, completion.Remove, inserted, caretPosition);
    }

    // any better ways?
    public void SetSuppressCompletions()
    {
        suppressCompletions = true;
    }

    public void Render(string? prefix, Color prefixColor)
    {
        const float Margin = 16f;
        const float Padding = 8f;

        Vector2 baseLoc = new Vector2(Margin, Engine.Height - Margin);
        Vector2 textBaseLoc = baseLoc + new Vector2(Padding, -Padding);

        float scale = config.Scale;
        float lineHeight = MiaoNetFont.ENZhsLineHeight * scale;
        float height = lineHeight + 2 * Padding;
        Draw.Rect(
            position: baseLoc - Vector2.UnitY * height,
            width: Engine.Width - 2 * Margin,
            height: height,
            color: Color.Black * (0x7f / 255f)
        );

        if (!string.IsNullOrEmpty(prefix))
        {
            MiaoNetFont.Draw(prefix, textBaseLoc, Vector2.UnitY, Vector2.One * scale, prefixColor);
            textBaseLoc.X += MiaoNetFont.Measure(prefix).X * scale + Padding;
        }

        Rectangle textBounds = new(
            (int)textBaseLoc.X,
            (int)(baseLoc.Y - Padding - lineHeight),
            Math.Max(0, (int)(Engine.Width - Margin - textBaseLoc.X)),
            (int)lineHeight
        );
        inputControl.Render(scale, textBounds);

        if (!inputControl.IsInputPaused && HasCompletions)
        {
            const float CompletionsPadding = 4f;
            Vector2 cBaseLoc = textBaseLoc + new Vector2(inputControl.CaretOffset, -lineHeight - Padding);
            Vector2 cTextBaseLoc = cBaseLoc + new Vector2(CompletionsPadding, -CompletionsPadding);
            float width = 0f;
            float totalHeight = lineHeight * completions.Count;
            foreach (var item in completions)
            {
                Vector2 size = MiaoNetFont.Measure(item.Display) * scale;
                width = Math.Max(width, size.X);
            }
            float cX = cBaseLoc.X;
            float cY = cBaseLoc.Y - totalHeight - CompletionsPadding * 2f;
            float cW = width + CompletionsPadding * 2f;
            float cH = totalHeight + CompletionsPadding * 2f;
            Draw.Rect(cX, cY, cW, cH, Color.Black * (0xaa / 255f));
            Draw.Rect(cX, cY, cW, 1f, Color.Cyan);
            Draw.Rect(cX - 3f, cY, 3f, cH, Color.CornflowerBlue);
            float curY = cTextBaseLoc.Y;
            for (int i = completions.Count - 1; i >= 0; i--)
            {
                bool selected = i == selectedCompletionIndex;
                Color c = selected ? Color.White : Color.LightGray;
                if (selected)
                {
                    float sX = cBaseLoc.X;
                    float sY = curY - lineHeight;
                    float sW = cW;
                    float sH = lineHeight;
                    Draw.Rect(sX, sY, sW, sH, Color.Wheat * (0x22 / 255f));
                    Draw.Rect(sX - 3f, sY, 3f, sH, Color.Wheat);
                }
                MiaoNetFont.Draw(completions[i].Display, new Vector2(cTextBaseLoc.X, curY), Vector2.UnitY, Vector2.One * scale, c);
                curY -= lineHeight;
            }
        }
    }
}
