namespace Celeste.Mod.MiaoNet;

// 1920 x 1080
// +-----------------------------------------------------------+
// | < Back                       Title                        |
// |   Emote list                 Editor            Preview    |
// |   [EmoteListLayout]          [FrameLayout]     [Stage]    |
// |                              or [TextField]    [Play]     |
// +-----------------------------------------------------------+
internal static class EditorLayout
{
    public const int Width = 1920;
    public const int CenterX = Width / 2;
    public const int TitleY = 78;
    public const int HeadingY = 184;
    private const int PanelTop = 130;
    private const int PanelBottom = 1045;
    public const int PanelBorder = 3;
    public const int PanelMargin = 35;
    public const int PanelGap = 12;
    public static Rectangle Panel(int left, int right) => new(left, PanelTop, right - left, PanelBottom - PanelTop);
    public const float TitleScale = 1.6f;
    public const float BackScale = 0.87f;
    public static readonly Rectangle Back = new(PanelMargin - LabelPadding, PanelTop - 80, 230, 80);

    public const int EditWidth = 700;
    public const int EditLeft = CenterX - EditWidth / 2;
    private const int EditInset = 14;
    public static readonly Rectangle EditPanel = Panel(EditLeft - EditInset, EditLeft + EditWidth + EditInset);
    public static readonly Rectangle EmoteListPanel = Panel(PanelMargin, EditPanel.Left - PanelGap);
    public static readonly Rectangle PreviewPanel = Panel(EditPanel.Right + PanelGap, Width - PanelMargin);
    public const float HintScale = 0.5f;
    public const int HintGap = 24;
    public static readonly Rectangle Hints = new(PreviewPanel.Left + 16, PanelBottom - 80, PreviewPanel.Width - 32, 70);
    public const int ThumbnailWidth = 90;
    public const int ThumbnailHeight = 60;
    public const int LabelPadding = 4;
    public static Rectangle Indicator(Rectangle area) => new(area.Left, area.Top + 8, 4, area.Height - 16);
    public const int ScrollBarWidth = 4;
    public const int MinThumbHeight = 20;
    public const float LabelScale = 0.8f;

    // | TextField: [ padding | text | padding ] |
    public static readonly Rectangle TextField = new(EditLeft + 20, 300, EditWidth - 40, 80);
    private const int Padding = 24;
    public static readonly Rectangle TextContent = new(TextField.X + Padding, TextField.Y, TextField.Width - 2 * Padding, TextField.Height);
    public const float TextScale = 0.85f;
}
