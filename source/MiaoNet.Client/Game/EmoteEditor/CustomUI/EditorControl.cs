namespace Celeste.Mod.MiaoNet;

internal class EditorControl
{
    public Rectangle Bounds { get; set; }
    public bool Visible { get; set; } = true;
    public bool Enabled { get; set; } = true;
    public bool Focused { get; internal set; }
    public int Index { get; set; }
    public EditorControl? FocusGroup { get; init; }
    public List<EditorControl> Children { get; } = [];
    public Action? Activate { get; set; }
    public Action<int>? Scroll { get; set; }
    public Action<EditorUI, Rectangle>? Paint { get; set; }

    public EditorControl(Rectangle bounds = default)
    {
        Bounds = bounds;
    }

    public EditorControl? HitTest(Point point, bool wheel = false)
    {
        if (!Visible || !Enabled)
            return null;
        for (int i = Children.Count - 1; i >= 0; i--)
        {
            var hit = Children[i].HitTest(point, wheel);
            if (hit is not null)
                return hit;
        }
        return Bounds.Contains(point) && (wheel ? Scroll is not null : Activate is not null) ? this : null;
    }

    public void Render(EditorUI ui, int offset = 0)
    {
        if (!Visible)
            return;
        offset += ui.BounceOffset(this);
        var area = Bounds;
        area.Y += offset;
        DrawContent(ui, area);
        foreach (var child in Children)
            child.Render(ui, offset);
    }

    protected virtual void DrawContent(EditorUI ui, Rectangle area) => Paint?.Invoke(ui, area);
}

internal sealed class EditorButton : EditorControl
{
    public string Text { get; set; }
    public bool Selected { get; set; }
    public bool Left { get; init; }
    public bool Framed { get; init; }
    private readonly float scale;

    public EditorButton(Rectangle bounds, string text, Action activate, float scale = EditorLayout.LabelScale) : base(bounds)
    {
        Text = text;
        Activate = activate;
        this.scale = scale;
    }

    protected override void DrawContent(EditorUI ui, Rectangle area)
    {
        if (Framed)
            ui.Panel(area);
        ui.Label(area, Text, scale, Enabled ? ui.ItemColor(Selected, Focused) : Color.DarkSlateGray, Left);
    }
}
