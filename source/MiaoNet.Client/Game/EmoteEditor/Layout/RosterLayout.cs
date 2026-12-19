namespace Celeste.Mod.MiaoNet;

// + Animation     + Text
// | thumb / text     keys | x  :
// | ...                   | x  : scrollbar
internal static class RosterLayout
{
    public const int Left = 55;
    public const int Width = 495;
    public const int VisibleRows = 9;
    public const int RowHeight = 75;
    public const float NameScale = 0.77f;
    public static readonly Rectangle AddAnimation = new(Left, 240, 245, 65);
    public static readonly Rectangle AddText = new(AddAnimation.Right, AddAnimation.Y, Width - AddAnimation.Width, AddAnimation.Height);
    public static readonly Rectangle ListArea = new(Left, 330, Width + 10, VisibleRows * RowHeight);

    public static Rectangle Row(int slot) => new(Left, ListArea.Top + slot * RowHeight, Width - 75, RowHeight);
    public static Rectangle Thumbnail(Rectangle row) => new(row.Left + 10, row.Center.Y - EditorLayout.ThumbnailHeight / 2,
        EditorLayout.ThumbnailWidth, EditorLayout.ThumbnailHeight);
    public static Rectangle Name(Rectangle row) => new(row.Left + 10, row.Top, row.Width - 135, row.Height);
    public static Rectangle Delete(Rectangle row) => new(row.Right + 5, row.Top, 65, row.Height);

    public static Rectangle Binding(Rectangle row, int index, int count)
    {
        int width = Math.Min(54, 115 / count);
        return new(row.Right - 5 - (index + 1) * width, row.Top + 10, width, row.Height - 20);
    }
}
