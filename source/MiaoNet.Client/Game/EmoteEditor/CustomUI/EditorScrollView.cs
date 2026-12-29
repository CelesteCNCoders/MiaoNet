namespace Celeste.Mod.MiaoNet;

internal sealed class EditorScrollView : EditorControl
{
    private readonly int visible;
    private int first;
    private int count;

    public event Action? Changed;

    public EditorScrollView(Rectangle bounds, int visible) : base(bounds)
    {
        this.visible = visible;
        Scroll = delta => First -= delta;
    }

    public int Count => count;

    public void Reset(int total, int start = 0)
    {
        count = total;
        first = Math.Clamp(start, 0, Math.Max(0, count - visible));
        Changed?.Invoke();
    }

    public int First
    {
        get => first;
        set
        {
            int next = Math.Clamp(value, 0, Math.Max(0, count - visible));
            if (first == next)
                return;
            first = next;
            Changed?.Invoke();
        }
    }

    protected override void DrawContent(EditorRenderer renderer, Rectangle area)
    {
        int last = Math.Max(0, count - visible);
        if (last == 0)
            return;
        int height = Math.Max(EditorLayout.MinThumbHeight, area.Height * visible / count);
        const int Width = EditorLayout.ScrollBarWidth;
        renderer.Shade(new(area.Right - Width, area.Top, Width, area.Height), Color.Black * 0.5f);
        renderer.Shade(new(area.Right - Width, area.Top + (area.Height - height) * First / last, Width, height), Color.White * 0.7f);
    }
}
