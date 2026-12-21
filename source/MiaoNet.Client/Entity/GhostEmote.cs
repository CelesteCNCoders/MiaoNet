using System.Collections;
using MiaoNet.Shared;

namespace Celeste.Mod.MiaoNet;

public sealed class GhostEmote : MiaoNetHudEntity
{
    public const float FixedSize = 128f;

    private float timer;
    private float popupAlpha = 1f;
    private float popupScale = 1f;
    private readonly Entity target;

    private readonly BakedEmoteData? emote;
    private readonly ChatText? text;

    public override Vector2 HudCenter => SceneAs<Level>().WorldToScreen(target.Center + new Vector2(0f, -22f));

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
        this.text = ChatText.Create(text, Color.White, ChatTextStyle.Outline);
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
        const float Margin = 8f;

        Vector2 position = target.Position;
        // - name offset - popup offset
        position.Y -= 16f + 6f;
        position = SceneAs<Level>().WorldToScreen(position);

        if (emote is not null)
        {
            var texture = emote.Sample(timer);
            float scale = baseScale * FixedSize / Math.Max(texture.Width, texture.Height);
            Vector2 size = new Vector2(texture.Width, texture.Height) * popupScale * scale;
            position = ScreenClamper.ClampIntoScreen(position, size, new Vector2(1f / 2f, 1f), Margin);
            texture.DrawJustified(position, new Vector2(0.5f, 1f), Color.White * baseAlpha * popupAlpha, popupScale * scale);
        }
        else
        {
            SafeGuard.Assert(text is not null);
            Vector2 size = new(MiaoNetFont.Measure(text), MiaoNetFont.ENZhsLineHeight);
            float scale = baseScale * Math.Max(
                Math.Min(1f, FixedSize * 4f / size.X), // for longer text
                (FixedSize / Math.Max(size.X, size.Y)) // for shorter text
            );
            position = ScreenClamper.ClampIntoScreen(position, size * popupScale * scale, new Vector2(1f / 2f, 1f), Margin);
            position.X -= size.X * popupScale * scale / 2f;
            MiaoNetFont.Draw(text, position, 1f, Vector2.One * popupScale * scale, baseAlpha * popupAlpha);
        }
    }
}
