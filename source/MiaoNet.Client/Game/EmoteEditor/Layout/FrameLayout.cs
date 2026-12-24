using static Celeste.Mod.MiaoNet.EditorLayout;

namespace Celeste.Mod.MiaoNet;

// | Gameplay       Gui       Portrait |
// | FPS                       < 7 >  |
// | Loop                      < On > |
// |                +                 |
// | thumb (count)   split  up dn del | :
internal static class FrameLayout
{
    public const int OptionWidth = EditWidth - 50;
    public const int FpsY = 340;
    public const int LoopY = 414;
    public const int VisibleRows = 7;
    private const int RowHeight = 70;
    private const int ButtonSize = 70;
    private const int SplitWidth = 135;
    public const float CategoryScale = 0.72f;
    public const float AddScale = 1.15f;
    public const float CountScale = 0.67f;
    private const int AddWidth = 180;
    public static readonly Rectangle AddFrame = new(CenterX - AddWidth / 2, 465, AddWidth, 60);
    public static readonly Rectangle ListArea = new(EditLeft + 5, AddFrame.Bottom + 10, EditWidth - 5, VisibleRows * RowHeight);

    public static Rectangle Category(int index)
    {
        const int Width = (EditWidth - 10) / 3;
        return new(EditLeft + index * Width, 230, Width, 70);
    }

    public static Rectangle Option(int y, int width) => new(CenterX - OptionWidth / 2, y - 36, width, 72);
    public static Rectangle Row(int slot) => new(ListArea.Left, ListArea.Top + slot * RowHeight, ListArea.Width, RowHeight);
    public static Rectangle Thumbnail(int y) => new(ListArea.Left + 10, y + (RowHeight - ThumbnailHeight) / 2, ThumbnailWidth, ThumbnailHeight);
    public static Rectangle Count(int y) => new(Thumbnail(y).Right + 20, y, 215, RowHeight);
    public static Rectangle Delete(int y) => new(ListArea.Right - 10 - ButtonSize, y, ButtonSize, RowHeight);
    public static Rectangle Down(int y) => new(Delete(y).Left - ButtonSize, y, ButtonSize, RowHeight);
    public static Rectangle Up(int y) => new(Down(y).Left - ButtonSize, y, ButtonSize, RowHeight);
    public static Rectangle Split(int y) => new(Up(y).Left - SplitWidth, y, SplitWidth, RowHeight);
}
