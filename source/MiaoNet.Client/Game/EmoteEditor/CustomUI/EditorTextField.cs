namespace Celeste.Mod.MiaoNet;

// TODO: Replace this temporary text field with ChatInputBox.
internal sealed class EditorTextField : EditorControl
{
    public EmoteEditorDraft? Draft { get; set; }
    public bool Editing { get; private set; }

    private readonly Action changed;

    public EditorTextField(Action changed) : base(EditorLayout.TextField)
    {
        this.changed = changed;
        Activate = Focus;
    }

    public void Focus()
    {
        if (!Editing)
            TextInput.OnInput += InputChar;
        Editing = true;
    }

    public void Blur()
    {
        if (Editing)
            TextInput.OnInput -= InputChar;
        Editing = false;
    }

    private void InputChar(char c)
    {
        var draft = Draft!;
        if (c == '\b' && draft.Text.Length > 0)
            draft.Text = draft.Text[..^1];
        else if (!char.IsControl(c) && MiaoNetFont.CanRender(c))
            draft.Text += c;
        else
            return;
        changed();
    }

    protected override void DrawContent(EditorUI ui, Rectangle area)
    {
        ui.Shade(area, Color.Black * (Editing ? 0.65f : 0.4f));
        ui.Label(EditorLayout.TextContent, Draft!.Text, EditorLayout.TextScale, left: true);
    }
}
