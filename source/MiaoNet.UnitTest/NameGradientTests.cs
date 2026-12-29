using MiaoNet.Shared;

namespace MiaoNet.UnitTest;

[TestClass]
public sealed class NameGradientTests
{
    [TestMethod]
    [DataRow("#a2F", 170, 34, 255)]
    [DataRow("#1144bB", 17, 68, 187)]
    public void AcceptsExistingColors(string value, int red, int green, int blue)
    {
        var (color, gradient) = NameGradient.Parse(value);
        Assert.IsNull(gradient);
        Assert.AreEqual(new Color(red, green, blue), color);
    }

    [TestMethod]
    public void RejectsInvalidValuesWithoutInterpretingCss()
    {
        foreach (string? value in new string?[]
        {
            null, "", "123456", "#12345", "#12345\0", "#12345 ", "#12345678", "#ZZZ",
            "H|#000000", "L|#123456|#123456", "V|#000|#FFF", "H|#000000|#FFFFFF|",
            "v|#000000|#000000|#000000|#000000|#000000", "V|#000000|#AAAAAG",
            "V:#000000|#AAAAAA", "linear-gradient(red, blue)", "url(x)"
        })
        {
            var (color, gradient) = NameGradient.Parse(value);
            Assert.AreEqual(Color.White, color, value);
            Assert.IsNull(gradient, value);
        }
    }

    [TestMethod]
    [DataRow("v|#ff0000|#00ff00")]
    [DataRow("H|#FF0000|#00FF00")]
    [DataRow("H|#FF0000|#00FF00|#0000FF")]
    [DataRow("H|#FF0000|#00FF00|#0000FF|#FFFFFF")]
    [DataRow("V|#FF0000|#00FF00")]
    [DataRow("V|#FF0000|#00FF00|#0000FF")]
    [DataRow("V|#FF0000|#00FF00|#0000FF|#FFFFFF")]
    public void OrderedStopsSurviveSerializationAndSampleEvenly(string value)
    {
        var (color, gradient) = NameGradient.Parse(value);
        Assert.IsNotNull(gradient);
        Assert.AreEqual(new Color(255, 0, 0), color);
        Assert.AreEqual(value[0] == 'H' ? GradientDirection.Horizontal : GradientDirection.Vertical, gradient.Direction);
        Assert.AreEqual(value.Length / 8, gradient.Stops.Length);
        Assert.AreEqual(gradient.Stops[0], gradient.Sample(-1));
        Assert.AreEqual(gradient.Stops[^1], gradient.Sample(2));
        Assert.AreEqual(new Color(128, 128, 0), gradient.Sample(.5f / (gradient.Stops.Length - 1)));

        var info = new PlayerInfo(99, "喵", "称号", "avatar.webp", Color.White, gradient);
        byte[] bytes = Serialize(info);
        var reader = new RefBinaryReader(bytes);
        PlayerInfo copy = PlayerInfo.Deserialize(ref reader);
        Assert.AreEqual(0, reader.BytesLeft);
        Assert.AreEqual("[称号] 喵", copy.DisplayName);
        Assert.AreEqual(info.AvatarUrl, copy.AvatarUrl);
        Assert.AreEqual(color, copy.Color);
        Assert.IsNotNull(copy.Gradient);
        Assert.AreEqual(gradient.Direction, copy.Gradient.Direction);
        for (int i = 0; i < gradient.Stops.Length; i++)
            Assert.AreEqual(gradient.Stops[i], copy.Gradient.Sample((float)i / (gradient.Stops.Length - 1)));

        var solid = new PlayerInfo(99, "喵", "称号", "avatar.webp", color);
        Assert.AreEqual(1 + 3 * (gradient.Stops.Length - 1), bytes.Length - Serialize(solid).Length);
    }

    [TestMethod]
    public void SolidNamesPreserveAlphaAndUseOneModeByte()
    {
        var info = new PlayerInfo(-1, "喵", "", "", new Color(20, 40, 60, 80));
        byte[] bytes = Serialize(info);
        CollectionAssert.AreEqual(new byte[] { 20, 40, 60, 80, 0 }, bytes[^5..]);
        var reader = new RefBinaryReader(bytes);
        PlayerInfo copy = PlayerInfo.Deserialize(ref reader);
        Assert.IsNull(copy.Gradient);
        Assert.AreEqual(info.Color, copy.Color);
        Assert.AreEqual("喵", copy.DisplayName);
    }

    [TestMethod]
    public void MalformedModeCountAndTruncationCannotBeReadAsAnotherPlayer()
    {
        byte[] header = Serialize(new PlayerInfo(0, "Test", "", "", Color.White))[..^1];
        foreach (byte[] suffix in new byte[][]
        {
            [], [3], [255], [1], [2, 0], [1, 1], [2, 5], [2, 255], [1, 2, 10, 20], [2, 4, 1, 2, 3]
        })
        {
            Assert.ThrowsExactly<InvalidDataException>(() => Read([.. header, .. suffix]));
        }
        header[^1] = 0;
        Assert.ThrowsExactly<InvalidDataException>(() => Read([.. header, 1, 2, 1, 2, 3]));

        static void Read(byte[] bytes)
        {
            var reader = new RefBinaryReader(bytes);
            PlayerInfo.Deserialize(ref reader);
        }
    }

    private static byte[] Serialize(PlayerInfo info)
    {
        using var stream = new MemoryStream();
        var writer = new RefBinaryWriter(stream);
        info.Serialize(ref writer);
        return stream.ToArray();
    }
}
