namespace Celeste.Mod.MiaoNet;

//       Title
//   [ Default ]
//   [ Action  ]
//   [ Action  ] (optional)
internal static class ConfirmationLayout
{
    public const int TitleY = 415;
    public const float TitleScale = 1.5f;
    private const int Width = 640;
    public static Rectangle Option(int index) => new(EditorLayout.CenterX - Width / 2, 515 + 75 * index, Width, 75);
    public static readonly Rectangle CaptureHelp = new(EditorLayout.CenterX - 700, Option(1).Y, 1400, 75);
}
