using System.Globalization;

namespace Celeste.Mod.MiaoNet;

internal sealed class ChatItem
{
    private readonly string? dateTimeText;
    private readonly ChatText messageText;
    private ChatTextLayout? messageLayout;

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

    private ChatTextLayout GetLayout(ChatUIConfig config)
    {
        float maxWidth = ChatUIConfig.MaxMessageWidth * ChatUIConfig.AutoWrapThreshold / config.Scale;
        if (messageLayout is null || messageLayout.MaxWidth != maxWidth)
            messageLayout = MiaoNetFont.Layout(messageText, maxWidth);
        return messageLayout;
    }

    public float GetHeight(ChatUIConfig config)
        => GetLayout(config).Height * config.Scale + 2 * config.MessageYPadding;

    public void Render(
        float x, float y, float messageLineHeight, float fade, ChatUIConfig config,
        float counterAnimClock, float counterPopProgress
    )
    {
        float scale = config.Scale;
        float lineHeight = MiaoNetFont.ENZhsLineHeight * scale;
        ChatTextLayout layout = GetLayout(config);
        float timeTextMaxWidth = TimeTextWidthRatio * lineHeight + 2 * TimeTextXPadding;
        float messageWidth = layout.Width * scale;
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
            if (config.FancyFoldCounter)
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
            Color.Black * fade * config.BackgroundOpacity
        );

        float drawAlpha = fade * config.TextOpacity;

        float curX = x + MessageXPadding;
        float firstLineY = y - config.MessageYPadding - layout.Height * scale + lineHeight;

        if (dateTimeText is not null)
        {
            MiaoNetFont.Draw(dateTimeText, new Vector2(curX + TimeTextXPadding, firstLineY),
                Vector2.UnitY, Vector2.One * scale, Color.CornflowerBlue * drawAlpha);
            curX += timeTextMaxWidth;
        }

        MiaoNetFont.Draw(layout, new Vector2(curX, y - config.MessageYPadding),
            Vector2.UnitY, Vector2.One * scale, drawAlpha);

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

        static void DrawSnappedRect(float x, float y, float width, float height, Color color)
        {
            float xi = MathF.Floor(x);
            float yi = MathF.Floor(y);
            float wi = MathF.Floor(x + width) - xi;
            float hi = MathF.Floor(y + height) - yi;

            Draw.Rect(xi, yi, wi, hi, color);
        }
    }

    private static string FormatDateTime(DateTime dateTime)
        => dateTime.ToLocalTime().ToString("T", CultureInfo.InvariantCulture);
}
