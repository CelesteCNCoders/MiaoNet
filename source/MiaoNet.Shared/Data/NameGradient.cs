using System.Globalization;

namespace MiaoNet.Shared;

public enum GradientDirection : byte
{
    Horizontal = 1,
    Vertical = 2
}

public sealed class NameGradient
{
    private readonly Color[] stops;

    public GradientDirection Direction { get; }
    public ReadOnlySpan<Color> Stops => stops;

    private NameGradient(GradientDirection direction, Color[] colors)
    {
        Direction = direction;
        stops = colors;
    }

    /// <summary>仅接受论坛约定的纯色及渐变格式。无效或未设置的颜色显示为白色。</summary>
    public static (Color Color, NameGradient? Gradient) Parse(string? value)
    {
        ReadOnlySpan<char> text = value.AsSpan();
        if (text.Length is 4 or 7 && TryColor(text, out Color solid))
            return (solid, null);

        if (text.Length is not (17 or 25 or 33) || text[0] is not ('H' or 'h' or 'V' or 'v'))
            return (Color.White, null);

        Color[] colors = new Color[text.Length / 8];
        for (int i = 0; i < colors.Length; i++)
        {
            int offset = 1 + 8 * i;
            if (text[offset] != '|' || !TryColor(text.Slice(offset + 1, 7), out colors[i]))
                return (Color.White, null);
        }

        var direction = text[0] is 'V' or 'v' ? GradientDirection.Vertical : GradientDirection.Horizontal;
        return (colors[0], new NameGradient(direction, colors));
    }

    private static bool TryColor(ReadOnlySpan<char> text, out Color color)
    {
        color = default;
        if (text[0] != '#')
            return false;
        // 数值解析允许字符串末尾有空字符，先逐位限定 ASCII 十六进制。
        foreach (char c in text[1..])
            if (!char.IsAsciiHexDigit(c))
                return false;
        int rgb = int.Parse(text[1..], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
        color = text.Length == 4
            ? new Color((rgb >> 8) * 17, ((rgb >> 4) & 15) * 17, (rgb & 15) * 17)
            : new Color(rgb >> 16, (rgb >> 8) & 255, rgb & 255);
        return true;
    }

    public Color Sample(float position)
    {
        float scaled = Math.Clamp(position, 0f, 1f) * (stops.Length - 1);
        int left = Math.Min((int)scaled, stops.Length - 2);
        float t = scaled - left;
        Color a = stops[left], b = stops[left + 1];
        return new Color(
            (int)MathF.Round(a.R + (b.R - a.R) * t),
            (int)MathF.Round(a.G + (b.G - a.G) * t),
            (int)MathF.Round(a.B + (b.B - a.B) * t)
        );
    }

    internal void Write(ref RefBinaryWriter writer)
    {
        writer.Write((byte)Direction);
        writer.Write((byte)stops.Length);
        // 首色已写入 PlayerInfo.Color。其余色标均为不透明 RGB。
        foreach (Color stop in stops.AsSpan(1))
        {
            writer.Write(stop.R);
            writer.Write(stop.G);
            writer.Write(stop.B);
        }
    }

    internal static NameGradient? Read(ref RefBinaryReader reader, Color first)
    {
        if (reader.BytesLeft < 1)
            throw new InvalidDataException("缺少名称颜色模式");
        byte mode = reader.ReadByte();
        if (mode == 0)
            return null;
        if (mode is not (1 or 2) || first.A != 255 || reader.BytesLeft < 1)
            throw new InvalidDataException("无效的名称渐变模式或首色");

        int count = reader.ReadByte();
        if (count is < 2 or > 4 || reader.BytesLeft < (count - 1) * 3)
            throw new InvalidDataException("渐变色数量或长度不正确");
        Color[] colors = new Color[count];
        colors[0] = first;
        for (int i = 1; i < count; i++)
            colors[i] = new Color(reader.ReadByte(), reader.ReadByte(), reader.ReadByte());

        return new NameGradient((GradientDirection)mode, colors);
    }
}
