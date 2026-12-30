using System.Globalization;
using System.Text;
using MiaoNet.Shared;

namespace Celeste.Mod.MiaoNet;

internal static class EmoteCodec
{
    public static (EmoteData? Animation, string? Text) Decode(string content)
    {
        // A leading backslash forces literal text only when the rest is a valid animation.
        bool hasTextPrefix = content.StartsWith('\\');
        ReadOnlySpan<char> candidate = hasTextPrefix ? content.AsSpan(1) : content;
        if (!TryParseAnimation(candidate, out var animation))
            return (null, UnescapeBackslashes(content));
        if (hasTextPrefix)
            return (null, UnescapeBackslashes(content[1..]));

        if (candidate.Contains('\\'))
            animation = new(animation.Fps, animation.Loop, animation.Category,
                UnescapePath(animation.Prefix), animation.Frames.Select(UnescapePath).ToArray());
        return (animation, null);
    }

    private static bool TryParseAnimation(ReadOnlySpan<char> content, out EmoteData animation)
    {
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

    private static string UnescapeBackslashes(string text)
        => text.Replace(@"\\", @"\", StringComparison.Ordinal);

    private static string UnescapePath(string path)
        => UnescapeBackslashes(path.Replace(@"\ ", " ", StringComparison.Ordinal));

    public static string FromLegacy(string content) => EscapeBackslashes(content);

    public static string EncodeText(string text)
    {
        string escaped = EscapeBackslashes(text);
        return TryParseAnimation(escaped, out _) ? @"\" + escaped : escaped;
    }

    public static bool TryEncodeAnimation(EmoteAtlasCategory category, int fps, bool loop,
        IReadOnlyList<string> frames, out string content)
    {
        content = string.Empty;
        if (!TryValidateAnimation(category, fps, loop, frames, out char categoryCode, out int prefixLength))
            return false;

        var encoded = new StringBuilder().Append(categoryCode);
        if (fps != EmoteData.DefaultFps)
            encoded.Append(fps.ToString(CultureInfo.InvariantCulture));
        encoded.Append(':').Append(EscapePath(frames[0][..prefixLength]));
        if (frames.Count > 1)
        {
            foreach (string frame in frames)
                encoded.Append(' ').Append(EscapePath(frame[prefixLength..]));
        }
        if (!loop)
            encoded.Append(" !");
        content = encoded.ToString();
        return true;
    }

    public static bool CanEncodeAnimation(EmoteAtlasCategory category, int fps, bool loop, IReadOnlyList<string> frames)
        => TryValidateAnimation(category, fps, loop, frames, out _, out _);

    private static bool TryValidateAnimation(EmoteAtlasCategory category, int fps, bool loop,
        IReadOnlyList<string> frames, out char categoryCode, out int prefixLength)
    {
        categoryCode = category switch
        {
            EmoteAtlasCategory.Portrait => 'p',
            EmoteAtlasCategory.Gui => 'i',
            EmoteAtlasCategory.Gameplay => 'g',
            _ => '\0'
        };
        prefixLength = 0;
        if (categoryCode == '\0' || fps is < 0 or > ushort.MaxValue || frames.Count is 0 or > byte.MaxValue)
            return false;

        prefixLength = GetPrefixLength(frames, loop);
        if (prefixLength < 0)
            return false;

        foreach (string frame in frames)
        {
            foreach (char c in frame)
                if (c != ' ' && char.IsWhiteSpace(c))
                    return false;

            ReadOnlySpan<char> suffix = frame.AsSpan(prefixLength);
            if (suffix.Length + suffix.Count(' ') + suffix.Count('\\') > byte.MaxValue)
                return false;
        }
        return true;
    }

    private static int GetPrefixLength(IReadOnlyList<string> frames, bool loop)
    {
        if (frames.Count == 1)
            return frames[0].Length;

        // Leave at least one character per suffix, even when two frames are identical.
        int length = frames.Min(frame => frame.Length) - 1;
        for (int i = 1; i < frames.Count && length > 0; i++)
            length = frames[0].AsSpan(0, length).CommonPrefixLength(frames[i]);

        // A standalone "!" at the end would turn off looping.
        if (loop && length >= 0 && frames[^1].AsSpan(length).SequenceEqual("!"))
            length--;
        return length;
    }

    private static string EscapeBackslashes(string text)
        => text.Replace(@"\", @"\\", StringComparison.Ordinal);

    private static string EscapePath(string path)
        => EscapeBackslashes(path).Replace(" ", @"\ ", StringComparison.Ordinal);
}
