namespace Celeste.Mod.MiaoNet;

internal readonly struct ChatTextDecorationMetrics
{
    private readonly float strikeCenter;
    private readonly float descenderBottom;
    private readonly float thickness;

    public ChatTextDecorationMetrics(float xTop, float xHeight, float descenderBottom)
    {
        strikeCenter = xTop + xHeight / 2f;
        this.descenderBottom = descenderBottom;
        thickness = xHeight / 8f;
    }

    public (float UnderlineTop, float StrikeTop, float Thickness) Scale(float scaleY)
    {
        float pixels = Math.Max(1f, MathF.Round(thickness * scaleY));
        return (descenderBottom * scaleY + pixels / 2f, strikeCenter * scaleY - pixels / 2f, pixels);
    }
}
