using static Celeste.Mod.MiaoNet.PreviewLayout;

namespace Celeste.Mod.MiaoNet;

internal sealed class EmotePreviewStage
{
    private readonly TileGrid platform;
    private readonly PreviewIdle idle = new();

    public EmotePreviewStage()
    {
        Calc.PushRandom(0);
        try
        {
            platform = GFX.FGAutotiler.GenerateBox('3', PlatformColumns, PlatformRows).TileGrid;
        }
        finally
        {
            Calc.PopRandom();
        }
    }

    public Vector2 EmotePosition(EditorRenderer renderer) => renderer.At(Center, Ground - GhostEmote.HeightAboveFeet * Scale);

    public void Update(float deltaTime) => idle.Update(deltaTime);

    public void Render(EditorRenderer renderer)
    {
        int left = Center - platform.TilesX * TileSize / 2;
        for (int x = 0; x < platform.TilesX; x++)
        {
            for (int y = 0; y < platform.TilesY; y++)
                platform.Tiles[x, y]?.Draw(renderer.At(left + x * TileSize, Ground + y * TileSize), Vector2.Zero, Color.White, Scale);
        }

        idle.Render(renderer);
    }
}
