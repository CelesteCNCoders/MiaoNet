namespace Celeste.Mod.MiaoNet;

internal sealed class EditorOption : EditorControl
{
    private readonly TextMenu.Item item;

    public EditorOption(TextMenu.Item item, Rectangle bounds, bool useMenuNavigation) : base(bounds)
    {
        this.item = item;
        Scroll = Adjust;
        Activate = () =>
        {
            if (item is TextMenu.OnOff)
                item.ConfirmPressed();
            else if (!useMenuNavigation)
                Adjust(MInput.Mouse.Position.X < Bounds.Right - item.RightWidth() / 2 ? -1 : 1);
        };
    }

    public void Adjust(int direction)
    {
        if (direction < 0)
            item.LeftPressed();
        else if (direction > 0)
            item.RightPressed();
    }

    protected override void DrawContent(EditorRenderer renderer, Rectangle area)
        => item.Render(renderer.At(area.X, area.Center.Y), Focused);
}
