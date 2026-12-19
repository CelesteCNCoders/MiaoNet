namespace Celeste.Mod.MiaoNet;

//       Title
//   [ Cancel  ]
//   [ Confirm ]
internal static class ConfirmationLayout
{
    public const int TitleY = 415;
    public const float TitleScale = 1.5f;
    private const int Width = 640;
    public static readonly Rectangle Cancel = new(EditorLayout.CenterX - Width / 2, 515, Width, 75);
    public static readonly Rectangle Confirm = new(Cancel.X, Cancel.Bottom, Width, Cancel.Height);
}
