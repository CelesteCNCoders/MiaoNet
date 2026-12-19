namespace Celeste.Mod.MiaoNet;

internal sealed class EditorTextField : EditorControl
{
    private EmoteEditorDraft? draft;
    private readonly TextInputControl inputControl = new() { MaxTextLength = 20 };

    public EmoteEditorDraft? Draft
    {
        get => draft;
        set
        {
            draft = value;
            inputControl.SetText(value?.Text ?? string.Empty);
        }
    }

    public bool Editing { get; private set; }

    private readonly Action changed;

    public EditorTextField(Action changed) : base(EditorLayout.TextField)
    {
        this.changed = changed;
        Activate = Focus;
    }

    public void Focus()
    {
        if (Editing)
            return;

        inputControl.SetText(Draft!.Text);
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
        Draft!.Text = inputControl.Text;
        changed();
    }

    public void Update() => inputControl.Update(allowCaretMovement: true);

    protected override void DrawContent(EditorUI ui, Rectangle area)
    {
        ui.Shade(area, Color.Black * (Editing ? 0.65f : 0.4f));
        Rectangle textBounds = EditorLayout.TextContent;
        textBounds.X += (int)ui.Offset + EditorLayout.LabelPadding;
        textBounds.Width -= EditorLayout.LabelPadding;
        int lineHeight = (int)(MiaoNetFont.ENZhsLineHeight * EditorLayout.TextScale);
        textBounds.Y += (textBounds.Height - lineHeight) / 2;
        textBounds.Height = lineHeight;
        inputControl.Render(EditorLayout.TextScale, textBounds);
    }
}
