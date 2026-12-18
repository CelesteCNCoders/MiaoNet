namespace MiaoNet.Shared;

internal static class Vector2RoundPolyfill
{
    public static Vector2 Round(this Vector2 position)
        => new((float)Math.Round(position.X), (float)Math.Round(position.Y));
}
