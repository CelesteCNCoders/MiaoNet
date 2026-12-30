using System.Globalization;
using System.Text;
using MiaoNet.Shared;

namespace Celeste.Mod.MiaoNet;

internal static class EmoteCodec
{
    // In settings, double literal backslashes and prefix text that looks like an animation with one backslash.
    public static string EncodeText(string text)
    {
        string escaped = EscapeBackslashes(text);
        return EmoteData.TryParse(escaped, out _) ? @"\" + escaped : escaped;
    }

    public static string FromLegacy(string content)
        => EmoteData.TryParse(content, out _) ? content : EscapeBackslashes(content);

    private static string EscapeBackslashes(string text)
        => text.Replace(@"\", @"\\", StringComparison.Ordinal);

    public static (EmoteData? Animation, string? Text) Decode(string content)
    {
        if (EmoteData.TryParse(content, out var animation))
            return (animation, null);

        if (content.StartsWith('\\') && EmoteData.TryParse(content[1..], out _))
            content = content[1..];
        return (null, content.Replace(@"\\", @"\", StringComparison.Ordinal));
    }

    public static bool TryEncodeAnimation(EmoteAtlasCategory category, int fps, bool loop,
        IReadOnlyList<string> frames, out string content)
    {
        content = string.Empty;
        if (frames.Count is 0 or > byte.MaxValue || fps is < 0 or > ushort.MaxValue)
            return false;

        char code = category switch
        {
            EmoteAtlasCategory.Portrait => 'p',
            EmoteAtlasCategory.Gui => 'i',
            EmoteAtlasCategory.Gameplay => 'g',
            _ => '\0'
        };
        if (code == '\0')
            return false;

        foreach (string frame in frames)
        {
            if (frame.Any(char.IsWhiteSpace))
                return false;
        }

        string fpsText = fps == EmoteData.DefaultFps ? string.Empty : fps.ToString(CultureInfo.InvariantCulture);
        var encoded = new StringBuilder().Append(code).Append(fpsText).Append(':');
        if (frames.Count == 1)
        {
            encoded.Append(frames[0]);
        }
        else
        {
            int prefixLength = frames[0].Length;
            for (int i = 1; i < frames.Count; i++)
                prefixLength = frames[0].AsSpan(0, prefixLength).CommonPrefixLength(frames[i]);

            int shortestFrameLength = frames.Min(frame => frame.Length);
            prefixLength = Math.Min(prefixLength, shortestFrameLength - 1);
            if (prefixLength < 0)
                return false;

            int longestSuffixLength = frames.Max(frame => frame.Length - prefixLength);
            if (longestSuffixLength > byte.MaxValue)
                return false;

            if (loop && frames[^1].Length - prefixLength == 1 && frames[^1][prefixLength] == '!')
            {
                if (prefixLength == 0 || longestSuffixLength == byte.MaxValue)
                    return false;
                prefixLength--;
            }

            encoded.Append(frames[0], 0, prefixLength);
            foreach (string frame in frames)
                encoded.Append(' ').Append(frame, prefixLength, frame.Length - prefixLength);
        }

        if (!loop)
            encoded.Append(" !");
        content = encoded.ToString();
        return true;
    }
}
