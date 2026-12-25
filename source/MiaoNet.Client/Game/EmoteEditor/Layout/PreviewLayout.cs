namespace Celeste.Mod.MiaoNet;

// |       Preview       |
// |       (emote)       |
// |         @           |
// | ===== Ground ====== |
// |        Play         |
internal static class PreviewLayout
{
    public const int Left = 1350;
    public const int Width = 500;
    public const int Center = Left + Width / 2;
    public const int Ground = 650;
    public const int Scale = EditorLayout.Width / 320;
    public const int TileSize = 8 * Scale;
    public const int PlatformColumns = 9;
    public const int PlatformRows = 3;
    public static readonly Rectangle Play = new(Center - 190, 805, 380, 80);
}
