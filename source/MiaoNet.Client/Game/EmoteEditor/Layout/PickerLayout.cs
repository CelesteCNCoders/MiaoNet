namespace Celeste.Mod.MiaoNet;

// | < Atlas / folder / ...             |    Preview    |
// | +----+ +----+ +----+ +----+ +----+ |     image     |
// | |icon| | ...                     : |               |
// | |name|                           : | group (count) |
// | +----+                           : | frame ...   : |
// |                                    |      Add      |
internal static class PickerLayout
{
    public static readonly Rectangle Up = new(60, 145, 75, 75);
    public static readonly Rectangle Breadcrumbs = new(Up.Right + 10, Up.Top, 1150, Up.Height);
    public const int SeparatorWidth = 40;
    public const int Columns = 5;
    public const int Rows = 4;
    private const int CellWidth = 236;
    private const int CellHeight = 185;
    private const int Gap = 10;
    public const float NameScale = 0.63f;
    public static readonly Rectangle Grid = new(Up.Left, 240, Columns * (CellWidth + Gap) + Gap, Rows * (CellHeight + Gap));
    public static Rectangle Cell(int slot) => new(Grid.X + slot % Columns * (CellWidth + Gap),
        Grid.Y + slot / Columns * (CellHeight + Gap), CellWidth, CellHeight);
    public static Rectangle FolderTab(Rectangle cell) => new(cell.Center.X - 53, cell.Top + 29, 46, 16);
    public static Rectangle FolderBody(Rectangle cell) => new(cell.Center.X - 53, cell.Top + 41, 106, 68);
    public static Rectangle FolderLine(Rectangle cell) => new(cell.Center.X - 53, cell.Top + 46, 106, 6);
    public static Rectangle Image(Rectangle cell) => new(cell.Center.X - 65, cell.Top + 8, 130, 120);
    public static Rectangle Name(Rectangle cell) => new(cell.Left + 5, Image(cell).Bottom, cell.Width - 10, 53);

    public const int VisibleChoices = 5;
    private const int ChoiceHeight = 70;
    public static readonly Rectangle Choices = new(Grid.Right + 30, 550, 520, VisibleChoices * ChoiceHeight);
    private static readonly int Divider = (Grid.Right + Choices.Left) / 2;
    public static readonly Rectangle BrowserPanel = EditorLayout.Panel(EditorLayout.PanelMargin, Divider - EditorLayout.PanelGap / 2);
    public static readonly Rectangle DetailsPanel = EditorLayout.Panel(Divider + EditorLayout.PanelGap / 2, EditorLayout.Width - EditorLayout.PanelMargin);
    public const float SourceScale = 0.46f;
    public static readonly Rectangle Preview = new(Choices.Center.X - 160, 245, 320, 270);
    public static readonly Rectangle PreviewWithSource = new(Preview.X, Preview.Y, Preview.Width, 210);
    public static readonly Rectangle Attribution = new(Choices.Left + 10, PreviewWithSource.Bottom + 4, Choices.Width - 20, 30);
    public static readonly Rectangle Compatibility = new(Attribution.X, Attribution.Bottom, Attribution.Width, 30);
    public static readonly Rectangle Add = new(Choices.Left + 40, Choices.Bottom + 30, Choices.Width - 80, 80);
    public static Rectangle Choice(int slot) => new(Choices.Left + 10, Choices.Top + slot * ChoiceHeight, Choices.Width - 30, ChoiceHeight);
}
