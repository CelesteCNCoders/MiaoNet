namespace Celeste.Mod.MiaoNet;

internal static class AvatarShapeMask
{
    private const float RoundedCornerRadius = 12f;

    public static float GetCoverage(AvatarShape shape, float x, float y, int size)
    {
        if (shape == AvatarShape.Rectangle)
            return 1f;

        float halfSize = size * 0.5f;
        float dx = x - halfSize;
        float dy = y - halfSize;
        float distance = shape switch
        {
            AvatarShape.Circle => MathF.Sqrt(dx * dx + dy * dy) - halfSize,
            AvatarShape.RoundedRectangle => GetRoundedRectangleDistance(dx, dy, halfSize),
            _ => throw new ArgumentOutOfRangeException(nameof(shape), shape, null)
        };

        return Math.Clamp(0.5f - distance, 0f, 1f);
    }

    private static float GetRoundedRectangleDistance(float dx, float dy, float halfSize)
    {
        float cornerRadius = Math.Min(RoundedCornerRadius, halfSize);
        float qx = MathF.Abs(dx) - (halfSize - cornerRadius);
        float qy = MathF.Abs(dy) - (halfSize - cornerRadius);
        float outsideDistance = MathF.Sqrt(
            Math.Max(qx, 0f) * Math.Max(qx, 0f)
            + Math.Max(qy, 0f) * Math.Max(qy, 0f)
        );
        float insideDistance = Math.Min(Math.Max(qx, qy), 0f);
        return outsideDistance + insideDistance - cornerRadius;
    }
}
