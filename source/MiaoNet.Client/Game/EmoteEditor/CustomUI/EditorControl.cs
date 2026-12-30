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
    public Action<EditorRenderer, Rectangle>? Paint { get; set; }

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

    public void Render(EditorRenderer renderer, int offset = 0)
    {
        if (!Visible)
            return;
        offset += renderer.BounceOffset(this);
        var area = Bounds;
        area.Y += offset;
        DrawContent(renderer, area);
        foreach (var child in Children)
            child.Render(renderer, offset);
    }

    protected virtual void DrawContent(EditorRenderer renderer, Rectangle area) => Paint?.Invoke(renderer, area);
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

    protected override void DrawContent(EditorRenderer renderer, Rectangle area)
    {
        if (Framed)
            renderer.Panel(area);
        if (!Enabled && Focused)
            renderer.Shade(area, renderer.HoverColor * 0.2f);
        renderer.Label(area, Text, scale, Enabled ? renderer.ItemColor(Selected, Focused) : Color.Gray * 0.5f, Left);
    }
}
