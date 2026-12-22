namespace Celeste.Mod.MiaoNet;

internal readonly struct ChatUILayout
{
    public const float Margin = 16f;
    public const float Padding = 8f;

    public const float TimeTextPadding = 2f;

    // Reserve a fixed column for HH:mm:ss, independent of the current timestamp.
    public static float TimestampWidth(float lineHeight) => 3.5625f * lineHeight + 2 * TimeTextPadding;

    public static float TextWidth(float messageWidth, float scale, float fontHeight, bool timestamp)
    {
        float column = timestamp ? TimestampWidth(fontHeight * scale) : 0f;
        return (messageWidth - 2 * Padding - column) / scale;
    }

    public float Scale { get; }
    public float LineHeight { get; }
    public float InputBoxHeight => LineHeight + 2 * Padding;
    public float InputBoxBottom { get; }
    public float InputBoxTop => InputBoxBottom - InputBoxHeight;
    public float TabsBottom => InputBoxTop - Padding;
    public float MessageBottom { get; }
    public float MessageHeight { get; }
    public float MessageTop => MessageBottom - MessageHeight;

    public bool FitsIdleMessage(float bottom, float height)
    {
        float top = bottom - height;
        return top >= Margin && MessageTop - top <= Math.Min(height / 2f, LineHeight);
    }

    public float IdleClipTop(float latestHeight, float messagePadding)
    {
        float limit = Math.Max(Margin, MessageTop - LineHeight);
        if (MessageBottom - latestHeight >= limit)
            return limit;

        // An oversized latest message has no complete-message boundary within the available space.
        float textBottom = MessageBottom - messagePadding;
        float lines = MathF.Floor((textBottom - limit) / LineHeight);
        return textBottom - lines * LineHeight;
    }

    public ChatUILayout(float screenHeight, float scale, float fontHeight, bool active, float heightRatio)
    {
        Scale = scale;
        LineHeight = fontHeight * Scale;
        InputBoxBottom = screenHeight - Margin;
        MessageBottom = active ? TabsBottom - LineHeight - Padding : InputBoxTop;
        MessageHeight = (MessageBottom - Margin) * heightRatio;
    }
}
