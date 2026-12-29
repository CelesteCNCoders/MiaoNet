using Monocle;

namespace Celeste.Mod.MiaoNet;

internal sealed class PreviewHair
{
    private const string BangsPath = "characters/player/bangs";
    private const string SegmentPath = "characters/player/hair00";
    private const float SegmentLength = 3f;
    private const float StepInFacing = 0.5f;
    private const float Approach = 64f;
    private static readonly Vector2 StepPerSegment = new(0f, 2f);
    private readonly List<MTexture> bangs = GFX.Game.GetAtlasSubtextures(BangsPath);
    private readonly MTexture segment = GFX.Game[SegmentPath];
    private readonly Vector2[] nodes = new Vector2[4];
    private float wave;
    private Vector2 hairOffset;
    private bool initialized;

    public void Update(Sprite sprite, float deltaTime)
    {
        if (!TryGetMetadata(sprite, out var metadata) || !metadata.HasHair)
            return;
        hairOffset = metadata.HairOffset;
        float size = sprite.Scale.X;
        Vector2 step = StepPerSegment * size;
        if (!initialized)
        {
            initialized = true;
            nodes[0] = new Vector2(PreviewLayout.Center, PreviewLayout.Ground) + new Vector2(0, -9 * size) + hairOffset * size;
            for (int i = 1; i < nodes.Length; i++)
                nodes[i] = nodes[i - 1] + new Vector2(-size, step.Y);
        }
        wave += deltaTime * 4f;
        nodes[0] = sprite.RenderPosition + new Vector2(0, -9 * size) + hairOffset * size;
        Vector2 target = nodes[0] + new Vector2(-StepInFacing * 2f * size, 0) + step;
        for (int i = 1; i < nodes.Length; i++)
        {
            float approach = (1f - (float)i / nodes.Length * 0.5f) * Approach * size;
            nodes[i] = Calc.Approach(nodes[i], target, approach * deltaTime);
            Vector2 offset = nodes[i] - nodes[i - 1];
            if (offset.Length() > SegmentLength * size)
                nodes[i] = nodes[i - 1] + offset.SafeNormalize() * SegmentLength * size;
            target = nodes[i] + new Vector2(-StepInFacing * size, 0) + step;
        }
    }

    public void Render(Sprite sprite, EditorRenderer renderer)
    {
        if (!TryGetMetadata(sprite, out var metadata) || !metadata.HasHair)
            return;
        Vector2 origin = new(5, 5);
        Color color = Player.NormalHairColor;
        Color border = Color.Black;
        int bang = Math.Clamp(metadata.Frame, 0, bangs.Count - 1);
        float size = sprite.Scale.X;
        for (int i = 0; i < nodes.Length; i++)
        {
            MTexture texture = i == 0 ? bangs[bang] : segment;
            Vector2 scale = GetScale(i, size);
            Vector2 position = renderer.At((int)nodes[i].X, (int)nodes[i].Y);
            texture.Draw(position + new Vector2(-1, 0), origin, border, scale);
            texture.Draw(position + new Vector2(1, 0), origin, border, scale);
            texture.Draw(position + new Vector2(0, -1), origin, border, scale);
            texture.Draw(position + new Vector2(0, 1), origin, border, scale);
        }
        for (int i = nodes.Length - 1; i >= 0; i--)
        {
            MTexture texture = i == 0 ? bangs[bang] : segment;
            texture.Draw(renderer.At((int)nodes[i].X, (int)nodes[i].Y), origin, color, GetScale(i, size));
        }
    }

    private static Vector2 GetScale(int index, float size)
    {
        float factor = 0.25f + (1f - (float)index / 4f) * 0.75f;
        return new Vector2((index == 0 ? 1f : factor) * size, factor * size);
    }

    private static bool TryGetMetadata(Sprite sprite, out PlayerAnimMetadata metadata)
    {
        metadata = null!;
        return sprite.Texture is not null && PlayerSprite.FrameMetadata.TryGetValue(sprite.Texture.AtlasPath, out metadata!);
    }
}
