using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Celeste.Mod.MiaoNet;

internal static class AvatarTextureProcessor
{
    private const int TargetSize = 64;
    private static int nextTextureId;

    public static VirtualTexture CreateShapedTexture(MTexture source, AvatarShape shape)
    {
        Texture2D sourceTexture = source.Texture.Texture_Safe;
        int cropSize = Math.Min(source.Width, source.Height);
        Rectangle crop = new(
            source.ClipRect.X + (source.Width - cropSize) / 2,
            source.ClipRect.Y + (source.Height - cropSize) / 2,
            cropSize,
            cropSize
        );
        Color[] sourcePixels = new Color[cropSize * cropSize];
        sourceTexture.GetData(0, crop, sourcePixels, 0, sourcePixels.Length);

        Color[] outputPixels = new Color[TargetSize * TargetSize];
        for (int y = 0; y < TargetSize; y++)
        {
            float sourceY = (y + 0.5f) * cropSize / TargetSize - 0.5f;
            for (int x = 0; x < TargetSize; x++)
            {
                float sourceX = (x + 0.5f) * cropSize / TargetSize - 0.5f;
                Color pixel = Sample(sourcePixels, cropSize, sourceX, sourceY);
                float coverage = AvatarShapeMask.GetCoverage(shape, x + 0.5f, y + 0.5f, TargetSize);
                outputPixels[y * TargetSize + x] = ApplyCoverage(pixel, coverage);
            }
        }

        VirtualTexture result = VirtualContent.CreateTexture(
            $"MiaoNet/avatar-shape-{Interlocked.Increment(ref nextTextureId)}",
            TargetSize,
            TargetSize,
            Color.Transparent
        );
        try
        {
            result.Texture.SetData(outputPixels);
            return result;
        }
        catch
        {
            result.Dispose();
            throw;
        }
    }

    private static Color Sample(Color[] pixels, int size, float x, float y)
    {
        x = Math.Clamp(x, 0f, size - 1f);
        y = Math.Clamp(y, 0f, size - 1f);
        int x0 = (int)x;
        int y0 = (int)y;
        int x1 = Math.Min(x0 + 1, size - 1);
        int y1 = Math.Min(y0 + 1, size - 1);
        float xBlend = x - x0;
        float yBlend = y - y0;
        Color top = Color.Lerp(pixels[y0 * size + x0], pixels[y0 * size + x1], xBlend);
        Color bottom = Color.Lerp(pixels[y1 * size + x0], pixels[y1 * size + x1], xBlend);
        return Color.Lerp(top, bottom, yBlend);
    }

    private static Color ApplyCoverage(Color pixel, float coverage)
        => new(
            Scale(pixel.R, coverage),
            Scale(pixel.G, coverage),
            Scale(pixel.B, coverage),
            Scale(pixel.A, coverage)
        );

    private static byte Scale(byte value, float coverage)
        => (byte)Math.Clamp((int)MathF.Round(value * coverage), 0, byte.MaxValue);
}
