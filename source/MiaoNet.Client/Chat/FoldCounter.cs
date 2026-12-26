namespace Celeste.Mod.MiaoNet;

// Animation math of the repeat counter shown on folded messages.
internal static class FoldCounter
{
    public const float PopDuration = 0.5f;
    public const float MaxScale = 2.2f;
    public const float MaxShakeAmplitude = 6f;

    // seconds of one full hue cycle once the count passes MaxRedCount
    public const float RainbowCyclePeriod = 3f;

    // the count where the color reaches full red, beyond it the color turns rainbow
    public const int MaxRedCount = 20;

    public static float GetScale(int count)
        => count <= 1 ? 1f : Math.Min(1f + 0.12f * (count - 1), MaxScale);

    // popProgress is elapsed/duration in [0, 1], expected to be eased by the caller
    public static float GetPopScale(float popProgress)
        => popProgress >= 1f ? 0f : 0.4f * (1f - popProgress);

    public static float GetShakeAmplitude(int count)
        => count < 3 ? 0f : Math.Min(0.5f * (count - 2), MaxShakeAmplitude);

    public static Color GetColor(int count, float animClock)
    {
        if (count <= MaxRedCount)
        {
            float redness = Math.Clamp((count - 2) / (float)(MaxRedCount - 2), 0f, 1f);
            return new Color(1f, 1f - redness, 1f - redness);
        }

        float hue = animClock / RainbowCyclePeriod % 1f;
        if (hue < 0f)
            hue += 1f;
        return HsvToRgb(hue, 1f, 1f);
    }

    // hue in [0, 1] wraps around, saturation and value in [0, 1]
    private static Color HsvToRgb(float hue, float saturation, float value)
    {
        hue -= MathF.Floor(hue);
        float chroma = value * saturation;
        float second = chroma * (1f - MathF.Abs(hue * 6f % 2f - 1f));
        float min = value - chroma;

        return MathF.Floor(hue * 6f) switch
        {
            0 => new Color(chroma + min, second + min, min),
            1 => new Color(second + min, chroma + min, min),
            2 => new Color(min, chroma + min, second + min),
            3 => new Color(min, second + min, chroma + min),
            4 => new Color(second + min, min, chroma + min),
            _ => new Color(chroma + min, min, second + min),
        };
    }
}
