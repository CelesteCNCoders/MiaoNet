using System.Globalization;

namespace Celeste.Mod.MiaoNet;

internal sealed class ChatItem
{
    private string? dateTimeText;
    private ChatText messageText;

    private const float MessageXPadding = 8f;

    // width of "00:00:00", the max width of the time text, though we need to avoid hardcoding...
    private const float TimeTextWidthRatio = 3.5625f;
    private const float TimeTextXPadding = 2f;

    // small left gap between the message text and the repeat counter
    private const float RepeatCounterGap = 4f;

    // how many times this message has been folded into, 1 means no counter drawn
    public int RepeatCount { get; set; } = 1;

    public ChatItem(DateTime dateTime, ChatText messageText)
    {
        this.dateTimeText = FormatDateTime(dateTime);
        this.messageText = messageText;
    }

    public ChatItem(ChatText messageText)
    {
        this.messageText = messageText;
    }

    public void Render(
        float x, float y, float fade, float backgroundOpacity, float textOpacity,
        float messageYPadding, float scale,
        bool fancyCounter, float counterAnimClock, float counterPopProgress
    )
    {
        float lineHeight = MiaoNetFont.ENZhsLineHeight * scale;
        float messageLineHeight = lineHeight + 2 * messageYPadding;
        float timeTextMaxWidth = TimeTextWidthRatio * lineHeight + 2 * TimeTextXPadding;
        float messageWidth = MiaoNetFont.Measure(messageText) * scale;
        float lineWidth = messageWidth;
        if (dateTimeText is not null)
            lineWidth += timeTextMaxWidth;

        // only the counter animates, the message text stays static
        string? counterText = null;
        float counterScale = 1f;
        float counterGapWidth = 0f;
        float counterShakeAmplitude = 0f;
        Color counterColor = Color.White;
        if (RepeatCount > 1)
        {
            counterText = $"X{RepeatCount}";
            counterGapWidth = RepeatCounterGap * scale;
            if (fancyCounter)
            {
                counterScale = FoldCounter.GetScale(RepeatCount)
                    + FoldCounter.GetPopScale(Ease.ElasticOut(Math.Clamp(counterPopProgress, 0f, 1f)));
                counterShakeAmplitude = FoldCounter.GetShakeAmplitude(RepeatCount) * scale;
                counterColor = FoldCounter.GetColor(RepeatCount, counterAnimClock);
            }
            // measure with pop scale and max shake so the box always covers the counter
            lineWidth += counterGapWidth + MiaoNetFont.Measure(counterText).X * scale * counterScale + counterShakeAmplitude;
        }

        DrawSnappedRect(
            x,
            y - messageLineHeight,
            lineWidth + 2 * MessageXPadding,
            messageLineHeight,
            Color.Black * fade * backgroundOpacity
        );

        float drawAlpha = fade * textOpacity;

        float curX = x + MessageXPadding;
        float curY = y - messageYPadding;

        if (dateTimeText is not null)
        {
            MiaoNetFont.Draw(dateTimeText, new Vector2(curX + TimeTextXPadding, curY),
                Vector2.UnitY, Vector2.One * scale, Color.CornflowerBlue * drawAlpha);
            curX += timeTextMaxWidth;
        }

        MiaoNetFont.Draw(messageText, new Vector2(curX, curY), 1f, Vector2.One * scale, drawAlpha);

        if (counterText is not null)
        {
            Vector2 shakeOffset = counterShakeAmplitude > 0f
                ? new Vector2(
                    (Random.Shared.NextSingle() * 2f - 1f) * counterShakeAmplitude,
                    (Random.Shared.NextSingle() * 2f - 1f) * counterShakeAmplitude
                )
                : Vector2.Zero;
            // vertically centered so scaling grows symmetrically
            MiaoNetFont.Draw(
                counterText,
                new Vector2(curX + messageWidth + counterGapWidth, y - messageLineHeight * 0.5f) + shakeOffset,
                new Vector2(0f, 0.5f),
                Vector2.One * scale * counterScale,
                counterColor * drawAlpha
            );
        }

        return;

        static void DrawSnappedRect(float x, float y, float width, float height, Color color)
        {
            float xi = MathF.Floor(x);
            float yi = MathF.Floor(y);
            float wi = MathF.Floor(x + width) - xi;
            float hi = MathF.Floor(y + height) - yi;

            MiaoNetBlur.DrawBackgroundRect(xi, yi, wi, hi, color);
        }
    }

    private static string FormatDateTime(DateTime dateTime)
        => dateTime.ToLocalTime().ToString("T", CultureInfo.InvariantCulture);
}
