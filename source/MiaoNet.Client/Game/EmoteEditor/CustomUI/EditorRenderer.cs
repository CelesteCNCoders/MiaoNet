namespace Celeste.Mod.MiaoNet;

internal sealed class EditorRenderer(EditorFocusManager focus)
{
    private static readonly Color SelectedColor = Calc.HexToColor("72DEFF");

    public float Offset { get; set; }
    public Color HoverColor { get; set; }
    public bool UseMenuNavigation => focus.UseMenuNavigation;

    public int BounceOffset(EditorControl control) => focus.BounceOffset(control);

    public Vector2 At(int x, int y) => new(x + Offset, y);

    public void Panel(Rectangle area)
    {
        const int Border = EditorLayout.PanelBorder;
        Color edge = Color.LightSteelBlue * 0.42f;
        int innerHeight = area.Height - 2 * Border;
        Shade(new(area.Left + Border, area.Top + Border, area.Width - 2 * Border, innerHeight), new Color(12, 14, 26) * 0.55f);
        Shade(new(area.Left, area.Top, area.Width, Border), edge);
        Shade(new(area.Left, area.Bottom - Border, area.Width, Border), edge);
        Shade(new(area.Left, area.Top + Border, Border, innerHeight), edge);
        Shade(new(area.Right - Border, area.Top + Border, Border, innerHeight), edge);
    }

    public void Shade(Rectangle area, Color color)
    {
        Draw.Rect(area.X + Offset, area.Y, area.Width, area.Height, color);
    }

    public void Label(Rectangle area, string text, float scale = EditorLayout.LabelScale, Color? color = null, bool left = false)
    {
        if (text.Length == 0)
            return;
        float width = MiaoNetFont.Measure(text).X;
        scale = Math.Min(scale, (area.Width - 2 * EditorLayout.LabelPadding) / width);
        MiaoNetFont.DrawOutline(text, At(left ? area.Left + EditorLayout.LabelPadding : area.Center.X, area.Center.Y),
            new Vector2(left ? 0f : 0.5f, 0.5f), Vector2.One * scale, color ?? Color.White);
    }

    public void Heading(int x, int width, string title)
    {
        ActiveFont.DrawEdgeOutline(title, At(x + width / 2, EditorLayout.HeadingY), new Vector2(0.5f), Vector2.One,
                Color.Gray, 3f, Color.DarkSlateBlue, 2f, Color.Black);
    }

    public Color ItemColor(bool selected, bool hover)
        => hover && (UseMenuNavigation || !selected) ? HoverColor : selected ? SelectedColor : Color.White;

    public int FrameThumbnail(Rectangle area, EmoteDraft draft, int index)
    {
        var atlas = BakedEmoteData.GetAtlas(draft.Category);
        string key = draft.Frames[index];
        var group = atlas.HasAtlasSubtextures(key) ? atlas.GetAtlasSubtextures(key) : null;
        Texture(area, group?[0] ?? GFX.Game.GetFallback());
        return group?.Count ?? 0;
    }

    public void Texture(Rectangle area, MTexture texture, Color? color = null)
    {
        texture.DrawCentered(At(area.Center.X, area.Center.Y), color ?? Color.White,
                Math.Min((float)area.Width / texture.Width, (float)area.Height / texture.Height));
    }
}
