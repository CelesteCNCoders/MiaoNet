using System.Collections;
using MiaoNet.Shared;

namespace Celeste.Mod.MiaoNet;

public sealed class GhostEmote : MiaoNetHudEntity
{
    public const float FixedSize = 128f;
    internal const int HeightAboveFeet = 22;

    private float timer;
    private float popupAlpha = 1f;
    private float popupScale = 1f;
    private readonly Entity target;

    private readonly BakedEmoteData? emote;
    private readonly string? text;

    public override Vector2 HudCenter => SceneAs<Level>().WorldToScreen(target.Center - Vector2.UnitY * HeightAboveFeet);

    private GhostEmote(Entity target, bool isOnSelf)
        : base(isOnSelf)
    {
        this.target = target;
        Add(new Coroutine(Routine()));
    }

    public GhostEmote(Entity target, BakedEmoteData emote, bool isOnSelf)
        : this(target, isOnSelf)
    {
        this.emote = emote;
    }

    public GhostEmote(Entity target, string text, bool isOnSelf)
        : this(target, isOnSelf)
    {
        this.text = text;
    }

    public override void Update()
    {
        base.Update();
        timer += Engine.RawDeltaTime;
    }

    private IEnumerator Routine()
    {
        float animTimer = 0.1f;

        while (animTimer >= 0f)
        {
            float t = 1f - animTimer / 0.1f;
            popupAlpha = Ease.CubeOut(t);
            popupScale = Ease.ElasticOut(t);

            animTimer -= Engine.RawDeltaTime;
            yield return null;
        }

        popupAlpha = 1f;
        popupScale = 1f;
        yield return 1f;

        animTimer = 0.5f;
        while (animTimer >= 0f)
        {
            float t = 1f - animTimer / 1f;
            popupAlpha = 1f - Ease.CubeIn(t);
            popupScale = 1f - 0.25f * Ease.CubeIn(t);

            animTimer -= Engine.RawDeltaTime;
            yield return null;
        }

        RemoveSelf();
        yield break;
    }

    public override void HudRender()
        => HudRender(1f);

    public override void HudRender(float opacity)
    {
        float baseAlpha = MiaoNetModule.Settings.EmoteOpacityValue * opacity;
        float baseScale = SceneAs<Level>().Zoom;
        Vector2 position = SceneAs<Level>().WorldToScreen(target.Position - Vector2.UnitY * HeightAboveFeet);
        DrawAt(position, emote?.Sample(timer), text, baseScale, baseAlpha, popupScale, popupAlpha);
    }

    internal static void DrawAt(Vector2 position, MTexture? texture, string? text, float baseScale, float baseAlpha, float popupScale, float popupAlpha, bool clamp = true)
    {
        const float Margin = 8f;
        if (texture is not null)
        {
            float scale = baseScale * FixedSize / Math.Max(texture.Width, texture.Height);
            if (clamp)
            {
                Vector2 size = new Vector2(texture.Width, texture.Height) * popupScale * scale;
                position = ScreenClamper.ClampIntoScreen(position, size, new Vector2(0.5f, 1f), Margin);
            }
            texture.DrawJustified(position, new Vector2(0.5f, 1f), Color.White * baseAlpha * popupAlpha, popupScale * scale);
        }
        else
        {
            SafeGuard.Assert(text is not null);
            Vector2 size = MiaoNetFont.Measure(text);
            float scale = baseScale * Math.Max(
                Math.Min(1f, FixedSize * 4f / size.X), // for longer text
                (FixedSize / Math.Max(size.X, size.Y)) // for shorter text
            );
            if (clamp)
                position = ScreenClamper.ClampIntoScreen(position, size * popupScale * scale, new Vector2(0.5f, 1f), Margin);
            MiaoNetFont.DrawOutlineBottomCentered(text, position, Vector2.One * popupScale * scale, Color.White * baseAlpha * popupAlpha);
        }
    }
}
