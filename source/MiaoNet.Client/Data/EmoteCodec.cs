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
        return TryParseAnimation(escaped, out _) ? @"\" + escaped : escaped;
    }

    public static string FromLegacy(string content) => EscapeBackslashes(content);

    private static string EscapeBackslashes(string text)
        => text.Replace(@"\", @"\\", StringComparison.Ordinal);

    private static string EscapePath(string path)
        => EscapeBackslashes(path).Replace(" ", @"\ ", StringComparison.Ordinal);

    private static bool TryParseAnimation(string content, out EmoteData animation)
    {
        if (!content.Contains(@"\ ", StringComparison.Ordinal))
            return EmoteData.TryParse(content, out animation);

        Span<Range> tokens = stackalloc Range[EmoteData.MaxTokenCount + 1];
        int count = 0;
        int start = 0;
        for (int i = 0; i <= content.Length && count < tokens.Length; i++)
        {
            if (i == content.Length || char.IsWhiteSpace(content[i]))
            {
                if (start < i)
                    tokens[count++] = start..i;
                start = i + 1;
            }
            else if (content[i] == '\\' && i + 1 < content.Length && content[i + 1] is '\\' or ' ')
                i++;
        }
        return EmoteData.TryParseTokens(content, tokens[..count], out animation);
    }

    private static string UnescapePath(string path)
        => path.Replace(@"\ ", " ", StringComparison.Ordinal).Replace(@"\\", @"\", StringComparison.Ordinal);

    public static (EmoteData? Animation, string? Text) Decode(string content)
    {
        if (TryParseAnimation(content, out var animation))
        {
            if (content.Contains('\\', StringComparison.Ordinal))
                animation = new(animation.Fps, animation.Loop, animation.Category,
                    UnescapePath(animation.Prefix), animation.Frames.Select(UnescapePath).ToArray());
            return (animation, null);
        }

        if (content.StartsWith('\\') && TryParseAnimation(content[1..], out _))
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
            if (frame.Any(c => c != ' ' && char.IsWhiteSpace(c)))
                return false;
        }

        string fpsText = fps == EmoteData.DefaultFps ? string.Empty : fps.ToString(CultureInfo.InvariantCulture);
        var encoded = new StringBuilder().Append(code).Append(fpsText).Append(':');
        if (frames.Count == 1)
        {
            encoded.Append(EscapePath(frames[0]));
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

            if (loop && frames[^1].Length - prefixLength == 1 && frames[^1][prefixLength] == '!')
            {
                if (prefixLength == 0)
                    return false;
                prefixLength--;
            }

            // Split before escaping so a common prefix cannot end halfway through an escape.
            encoded.Append(EscapePath(frames[0][..prefixLength]));
            foreach (string frame in frames)
            {
                string suffix = EscapePath(frame[prefixLength..]);
                if (suffix.Length > byte.MaxValue)
                    return false;
                encoded.Append(' ').Append(suffix);
            }
        }

        if (!loop)
            encoded.Append(" !");
        content = encoded.ToString();
        return true;
    }
}
