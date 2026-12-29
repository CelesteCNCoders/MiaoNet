namespace Celeste.Mod.MiaoNet;

internal sealed class EditorUI
{
    private readonly Wiggler selection = Wiggler.Create(0.25f, 3f);
    private EditorControl? focused;
    private EditorControl? bouncing;
    private int focusedIndex;
    public float Offset { get; set; }
    public static readonly Color SelectedColor = Calc.HexToColor("72DEFF");
    public Color HoverColor { get; set; }
    public bool UseMenuNavigation { get; }

    public EditorUI(Entity owner, bool useMouse)
    {
        UseMenuNavigation = !useMouse;
        selection.UseRawDeltaTime = true;
        owner.Add(selection);
    }

    public int BounceOffset(EditorControl control)
        => control == bouncing ? (int)MathF.Round(selection.Value * 8f) : 0;

    public void Focus(EditorControl? control)
    {
        if (focused == control && focusedIndex == (control?.Index ?? 0))
            return;
        if (focused is not null)
            focused.Focused = false;
        bouncing = null;
        if (control is not null)
        {
            control.Focused = true;
            if (UseMenuNavigation)
            {
                var group = control.FocusGroup;
                bouncing = group is not null && (group != focused?.FocusGroup || focusedIndex != control.Index) ? group : control;
                selection.Start();
            }
        }
        focused = control;
        focusedIndex = control?.Index ?? 0;
    }

    public void Dispatch(EditorControl root, EditorControl? navigationTarget, EditorCommand command)
    {
        if (UseMenuNavigation)
        {
            if (command == EditorCommand.Confirm)
                navigationTarget?.Activate?.Invoke();
            return;
        }
        var point = MousePoint();
        int wheel = Math.Sign(MInput.Mouse.WheelDelta);
        if (wheel != 0)
            root.HitTest(point, wheel: true)?.Scroll?.Invoke(wheel);
        if (MInput.Mouse.PressedLeftButton)
            root.HitTest(point)?.Activate?.Invoke();
    }

    public static Point MousePoint()
    {
        Vector2 position = MInput.Mouse.Position;
        return new((int)position.X, (int)position.Y);
    }

    public static string Local(string key) => Dialog.Clean("miaonet_options_emote_editor_" + key);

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

    public int FrameThumbnail(Rectangle area, EmoteEditorDraft draft, int index)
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
