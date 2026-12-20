using System;
using System.Text;
using Microsoft.Xna.Framework.Graphics;

namespace Celeste.Mod.MiaoNet;

// The cog at bottom left. This is treated specially because
// it should be updated even without state and connection
public sealed class StatusComponent : MiaoNetComponent
{
    private const float Acceleration = 24f;
    private const float MaxSpinSpeed = 8f;
    private const int MinimumTextScore = 12;
    private const int MaximumTextScore = 67;
    private const float MinimumDuration = 1.35f;
    private const float MaximumDuration = 8f;
    private const float AnimationInDuration = 1f / 12f;
    private const float AnimationOutDuration = 1f / 12f;

    private bool spinning;
    private float spinSpeed;
    private float timer;
    private float visibilityProgress;
    private string? statusMessage;
    private float rotation;

    public StatusComponent(MiaoNetContext context)
        : base(context)
    {
    }

    public void ShowStatusMessage(string message, bool spin = false)
    {
        spinning = spin;
        timer = GetDisplayDuration(message);
        statusMessage = message;
    }

    private static float GetDisplayDuration(string message)
    {
        int textScore = 0;
        foreach (Rune rune in message.EnumerateRunes())
            textScore += rune.IsAscii ? 1 : 3;

        float progress = Math.Clamp(
            (textScore - MinimumTextScore) / (float)(MaximumTextScore - MinimumTextScore),
            0f,
            1f
        );
        return MathHelper.Lerp(MinimumDuration, MaximumDuration, progress);
    }

    public override void Update()
    {
        float deltaTime = Engine.RawDeltaTime;

        if (statusMessage is not null)
        {
            if (timer > 0f)
            {
                visibilityProgress += deltaTime / AnimationInDuration;
                if (visibilityProgress > 1f)
                    visibilityProgress = 1f;

                if (!spinning)
                {
                    timer -= deltaTime;
                    if (timer < 0f)
                        timer = 0f;
                }
            }
            else
            {
                visibilityProgress -= deltaTime / AnimationOutDuration;
                if (visibilityProgress < 0f)
                    visibilityProgress = 0f;
                if (visibilityProgress == 0f)
                {
                    statusMessage = null;
                    timer = 0f;
                    rotation = 0f;
                }
            }
        }

        if (spinning)
            spinSpeed = Calc.Approach(spinSpeed, MaxSpinSpeed, Acceleration * deltaTime);
        else
            spinSpeed = Calc.Approach(spinSpeed, 0f, Acceleration * 1.5f * deltaTime);

        rotation += deltaTime * spinSpeed;
        rotation = Calc.WrapAngle(rotation);
    }

    public override void Render()
    {
        if (statusMessage is null)
            return;

        float scaleProgress = Ease.SineOut(visibilityProgress);
        float scale = 1f / 3.5f * MathHelper.Lerp(15f / 16f, 1f, scaleProgress);
        float textScale = MathHelper.Lerp(0.8f, 1f, scaleProgress);
        Color color = Color.White * visibilityProgress;
        Vector2 pos = new(64f, Engine.Height - 64f);
        var tex = GFX.Gui["reloader/cogwheel"];
        DrawOutlineCentered(tex, pos + new Vector2(tex.Width, -tex.Height) / 2f * scale, color, scale, rotation);
        pos.X += tex.Width * scale + 32f;
        MiaoNetFont.DrawOutline(
            statusMessage,
            pos,
            Vector2.UnitY,
            Vector2.One * textScale,
            color
        );
    }

    private static void DrawOutlineCentered(MTexture texture, Vector2 position, Color color, float scale, float rotation)
    {
        float scaleFix = texture.ScaleFix;
        scale *= scaleFix;
        Rectangle clipRect = texture.ClipRect;
        Vector2 origin = (texture.Center - texture.DrawOffset) / scaleFix;
        for (int i = -1; i <= 1; i++)
        {
            for (int j = -1; j <= 1; j++)
            {
                if (i != 0 || j != 0)
                {
                    float alpha = color.A / 255f;
                    Draw.SpriteBatch.Draw(
                        texture.Texture.Texture_Safe,
                        position + new Vector2(i, j),
                        clipRect,
                        Color.Black * MathF.Pow(alpha, 3f), // diff from original DrawOutlineCentered
                        rotation, origin, scale, SpriteEffects.None, 0f
                    );
                }
            }
        }

        Draw.SpriteBatch.Draw(texture.Texture.Texture_Safe, position, clipRect, color, rotation, origin, scale, SpriteEffects.None, 0f);
    }
}
