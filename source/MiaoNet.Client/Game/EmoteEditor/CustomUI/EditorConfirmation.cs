namespace Celeste.Mod.MiaoNet;

internal sealed class EditorConfirmation : EditorControl
{
    private readonly string title;
    private float fade;
    private int index;
    public EditorControl Target => Children[index];

    public EditorConfirmation(string title, string confirm, Action accept, Action close)
    {
        this.title = title;
        Children.Add(new EditorButton(ConfirmationLayout.Cancel, EditorUI.Local("cancel"), close, 1f));
        Children.Add(new EditorButton(ConfirmationLayout.Confirm, confirm, () =>
        {
            close();
            accept();
        }, 1f));
    }

    public void Update(EditorCommand command)
    {
        fade = Calc.Approach(fade, 1f, 8f * Engine.RawDeltaTime);
        if (command is EditorCommand.Up or EditorCommand.Down or EditorCommand.Next or EditorCommand.Previous)
            index = 1 - index;
    }

    protected override void DrawContent(EditorUI ui, Rectangle area)
    {
        Draw.Rect(0, 0, Engine.Width, Engine.Height, Color.Black * (0.9f * fade));
        ActiveFont.DrawEdgeOutline(title, ui.At(EditorLayout.CenterX, ConfirmationLayout.TitleY),
            new Vector2(0.5f), Vector2.One * ConfirmationLayout.TitleScale, Color.Gray, 4f, Color.DarkSlateBlue, 2f, Color.Black);
    }
}
