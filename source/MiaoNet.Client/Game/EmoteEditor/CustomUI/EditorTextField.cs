namespace Celeste.Mod.MiaoNet;

internal sealed class EditorTextField : EditorControl
{
    private readonly TextInputControl inputControl = new() { MaxTextLength = 20 };
    private EmoteDraft? draft;

    public event Action? TextChanged;

    public bool Editing { get; private set; }

    public EditorTextField() : base(EditorLayout.TextField)
    {
        Activate = Focus;
    }

    public void Bind(EmoteDraft? value)
    {
        Blur();
        draft = value is { IsSprite: false } ? value : null;
        Visible = draft is not null;
        inputControl.SetText(draft?.Text ?? string.Empty);
    }

    public void Focus()
    {
        if (Editing || draft is null)
            return;

        inputControl.SetText(draft.Text);
        inputControl.TextChanged += OnTextChanged;
        inputControl.Activate();
        Editing = true;
    }

    public void Blur()
    {
        if (!Editing)
            return;

        inputControl.TextChanged -= OnTextChanged;
        inputControl.Deactivate();
        Editing = false;
    }

    private void OnTextChanged()
    {
        draft!.Text = inputControl.Text;
        TextChanged?.Invoke();
    }

    public void Update() => inputControl.Update(allowCaretMovement: true);

    protected override void DrawContent(EditorRenderer renderer, Rectangle area)
    {
        renderer.Shade(area, Color.Black * (Editing ? 0.65f : 0.4f));
        Rectangle textBounds = EditorLayout.TextContent;
        textBounds.X += (int)renderer.Offset + EditorLayout.LabelPadding;
        textBounds.Width -= EditorLayout.LabelPadding;
        int lineHeight = (int)(MiaoNetFont.ENZhsLineHeight * EditorLayout.TextScale);
        textBounds.Y += (textBounds.Height - lineHeight) / 2;
        textBounds.Height = lineHeight;
        inputControl.Render(EditorLayout.TextScale, textBounds);
    }
}
