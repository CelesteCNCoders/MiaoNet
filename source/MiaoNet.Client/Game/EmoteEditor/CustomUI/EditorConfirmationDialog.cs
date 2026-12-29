namespace Celeste.Mod.MiaoNet;

internal sealed class EditorConfirmationDialog : EditorControl
{
    private readonly string title;
    private float fade;
    private int index;
    public EditorControl NavigationTarget => Children[index];

    public EditorConfirmationDialog(string title, Action close, string cancel, params (string Label, Action Execute)[] options)
    {
        this.title = title;
        Children.Add(new EditorButton(ConfirmationLayout.Option(0), cancel, close, 1f));
        foreach (var option in options)
            Children.Add(new EditorButton(ConfirmationLayout.Option(Children.Count), option.Label, () =>
            {
                close();
                option.Execute();
            }, 1f));
    }

    public void Update(EditorCommand command)
    {
        fade = Calc.Approach(fade, 1f, 8f * Engine.RawDeltaTime);
        if (command is EditorCommand.Up or EditorCommand.Down or EditorCommand.Next or EditorCommand.Previous)
            index = EditorNavigation.SwitchRegion(index, Children.Count,
                command == EditorCommand.Up ? EditorCommand.Previous : command);
    }

    protected override void DrawContent(EditorRenderer renderer, Rectangle area)
    {
        Draw.Rect(-1f, -1f, Engine.Width + 2, Engine.Height + 2, Color.Black * (0.9f * fade));
        ActiveFont.DrawEdgeOutline(title, renderer.At(EditorLayout.CenterX, ConfirmationLayout.TitleY),
            new Vector2(0.5f), Vector2.One * ConfirmationLayout.TitleScale, Color.Gray, 4f, Color.DarkSlateBlue, 2f, Color.Black);
    }
}
