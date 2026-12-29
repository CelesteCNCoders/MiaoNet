// 使用独立的 GD/libwebp 样本与首帧测试检查头像解码。
using Celeste.Mod.MiaoNet;
using OneImage;

namespace MiaoNet.UnitTest;

[TestClass]
public sealed class AvatarImageTests
{
    internal const string Lossless = "UklGRhwAAABXRUJQVlA4TBAAAAAvAQAAEA8Q8x/zH4yM6H8A";
    private const string Lossy = "UklGRloAAABXRUJQVlA4WAoAAAAQAAAAAQAAAAAAQUxQSAMAAAAA/wAAVlA4IDAAAADQAQCdASoCAAEAAUAmJaACdLoB+AADsAD+8ut//NgVzXPv9//S4P0uD9Lg/9KQAAA=";

    [TestMethod]
    [DataRow(Lossless)]
    [DataRow(Lossy)]
    public void WebpPreservesAlpha(string encoded)
    {
        byte[] png = AvatarImage.ToPng(Convert.FromBase64String(encoded));
        Assert.IsTrue(png.AsSpan().StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }));
        Image image = Image.Load(png);
        Assert.AreEqual(2, image.Width);
        Assert.AreEqual(1, image.Height);
        var pixels = image.ToArray<Rgba32>();
        Assert.AreEqual((byte)255, pixels[0].A);
        Assert.AreEqual((byte)0, pixels[1].A);
        Assert.IsGreaterThan(pixels[0].B, pixels[0].R);
    }

    [TestMethod]
    public void AnimatedWebpUsesFirstFrame()
    {
        Image first = Image.FromPixels<Rgba32>([new(255, 0, 0, 255)], 1, 1);
        Image second = Image.FromPixels<Rgba32>([new(0, 0, 255, 255)], 1, 1);
        using MemoryStream source = new();
        Image.FromFrames([first, second]).Save(source, WebPFormat.Instance);
        Assert.AreEqual(2, Image.Load(source.ToArray()).FrameCount);
        Image result = Image.Load(AvatarImage.ToPng(source.ToArray()));
        Assert.AreEqual(1, result.FrameCount);
        var pixel = result.ToArray<Rgba32>()[0];
        Assert.IsGreaterThan(pixel.B, pixel.R);
    }

    [TestMethod]
    public void PngAndJpegStayProportional()
    {
        foreach (IImageFormat format in new IImageFormat[] { PngFormat.Instance, JpegFormat.Instance })
        {
            using MemoryStream input = new();
            Image.FromPixels<Rgba32>(new Rgba32[1024 * 4], 1024, 4).Save(input, format);
            Image result = Image.Load(AvatarImage.ToPng(input.ToArray()));
            Assert.AreEqual(512, result.Width);
            Assert.AreEqual(2, result.Height);
        }
    }

    [TestMethod]
    public void RejectsInvalidAndOversizedFiles()
    {
        Assert.ThrowsExactly<InvalidDataException>(() => AvatarImage.ToPng("<html>error</html>"u8.ToArray()));
        Assert.ThrowsExactly<InvalidDataException>(() => AvatarImage.ToPng(new byte[AvatarImage.MaxBytes + 1]));
        using MemoryStream input = new();
        Image.FromPixels<Rgba32>(new Rgba32[4097], 4097, 1).Save(input, PngFormat.Instance);
        Assert.ThrowsExactly<InvalidDataException>(() => AvatarImage.ToPng(input.ToArray()));
    }
}
