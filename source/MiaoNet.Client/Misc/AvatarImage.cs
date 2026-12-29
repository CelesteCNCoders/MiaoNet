// 将论坛头像的首帧规范化为游戏可直接加载的透明 PNG。
using OneImage;
using Image = OneImage.Image;

namespace Celeste.Mod.MiaoNet;

internal static class AvatarImage
{
    internal const int MaxBytes = 5 * 1024 * 1024;
    private const int MaxDimension = 4096;

    private static readonly LoadOptions Options = new()
    {
        Configuration = new ImageConfiguration()
            .Add(WebPFormat.Instance).Add(PngFormat.Instance).Add(JpegFormat.Instance).Add(GifFormat.Instance),
        Limits = new ImageLimits
        {
            MaxDimension = MaxDimension,
            MaxPixelsPerFrame = MaxDimension * MaxDimension,
            MaxTotalPixels = 64 * 1024 * 1024,
            MaxMetadataBytes = 512 * 1024
        },
        MaxDegree = 1
    };

    public static byte[] ToPng(ReadOnlyMemory<byte> source)
    {
        if (source.Length is 0 or > MaxBytes)
            throw new InvalidDataException("头像文件为空或超过大小限制。");

        try
        {
            Image image = Image.Load(source, Options);
            if (image.FrameCount > 1)
                image = image.SelectFrames(0);

            // 避免超大纹理占用游戏显存，保持原比例，不放大小图。
            using MemoryStream png = new();
            Image.Thumbnail(image, 512, 512, Fit.Contain, upscale: false)
                .Save(png, PngFormat.Instance, new SaveOptions { MaxDegree = 1 });
            return png.ToArray();
        }
        catch (ImageException e)
        {
            throw new InvalidDataException("无法解析头像图片。", e);
        }
    }
}
