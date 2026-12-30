using Aoore = System.ArgumentOutOfRangeException;

namespace MiaoNet.Shared;

public readonly struct EmoteData : IRefBinarySerializable<EmoteData>
{
    public const int DefaultFps = 7;

    public ushort Fps { get; }

    public bool Loop { get; }

    public EmoteAtlasCategory Category { get; }

    public string Prefix { get; }

    public IReadOnlyList<string> Frames { get; }

    public EmoteData(ushort fps, bool loop, EmoteAtlasCategory category, string prefix, IReadOnlyList<string> frames)
    {
        Aoore.ThrowIfEqual(frames.Count, 0);
        Aoore.ThrowIfGreaterThan(frames.Count, byte.MaxValue);
        foreach (var frame in frames)
            Aoore.ThrowIfGreaterThan(frame.Length, byte.MaxValue);

        Fps = fps;
        Loop = loop;
        Category = category;
        Prefix = prefix;
        Frames = frames;
    }

    public EmoteData(bool loop, EmoteAtlasCategory category, string prefix, string[] frames)
        : this(DefaultFps, loop, category, prefix, frames)
    {
    }

    #region Parsing

    internal const int MaxTokenCount = byte.MaxValue + 2; // Header, frame suffixes and optional loop marker.

    // <category><fps?>:<prefix> <frame1> <frame2> ... <frameN> !
    public static bool TryParse(string text, out EmoteData emoteData)
    {
        Span<Range> tokens = stackalloc Range[MaxTokenCount + 1];
        ReadOnlySpan<char> input = text.AsSpan();
        int count = input.SplitAny(tokens, ReadOnlySpan<char>.Empty, StringSplitOptions.RemoveEmptyEntries);
        return TryParseTokens(input, tokens[..count], out emoteData);
    }

    internal static bool TryParseTokens(ReadOnlySpan<char> input, ReadOnlySpan<Range> tokens, out EmoteData emoteData)
    {
        int count = tokens.Length;
        if (count is 0 or > MaxTokenCount)
            goto Failed;

        ReadOnlySpan<char> part1 = input[tokens[0]];
        char cateChar = part1[0];

        if (!TryParseCategory(cateChar, out var category))
            goto Failed;


        int nextColonIndex = part1.IndexOf(':');
        if (nextColonIndex == -1)
            goto Failed;

        ushort fps = DefaultFps;
        ReadOnlySpan<char> fpsCharSpan = part1[1..nextColonIndex];
        if (!(fpsCharSpan.IsEmpty || ushort.TryParse(fpsCharSpan, out fps)))
            goto Failed;

        ReadOnlySpan<char> prefix = part1[(nextColonIndex + 1)..];

        bool loop = count == 1 || !input[tokens[count - 1]].SequenceEqual("!");
        int frameCount = count - (loop ? 1 : 2);
        if (frameCount > byte.MaxValue)
            goto Failed;

        string[] frames = frameCount == 0 ? [string.Empty] : new string[frameCount];
        for (int i = 0; i < frameCount; i++)
        {
            var frame = input[tokens[i + 1]];
            if (frame.Length > byte.MaxValue)
                goto Failed;
            frames[i] = frame.ToString();
        }

        emoteData = new EmoteData(fps, loop, category, prefix.ToString(), frames);
        return true;
    Failed:
        emoteData = default;
        return false;
    }

    private static bool TryParseCategory(char c, out EmoteAtlasCategory category)
    {
        switch (char.ToLowerInvariant(c))
        {
        case 'p':
            category = EmoteAtlasCategory.Portrait;
            return true;
        case 'i':
            category = EmoteAtlasCategory.Gui;
            return true;
        case 'g':
            category = EmoteAtlasCategory.Gameplay;
            return true;
        default:
            category = default;
            return false;
        }
    }

    #endregion

    public void Serialize(ref RefBinaryWriter writer)
    {
        writer.Write(Fps);
        writer.Write(Loop);
        writer.Write((byte)Category);
        writer.Write(Prefix);
        writer.Write((byte)Frames.Count);
        foreach (var frame in Frames)
            writer.Write(frame);
    }

    public static EmoteData Deserialize(ref RefBinaryReader reader)
    {
        ushort fps = reader.ReadUInt16();
        bool loop = reader.ReadBoolean();
        EmoteAtlasCategory category = (EmoteAtlasCategory)reader.ReadByte();
        string prefix = reader.ReadString();
        int framesCount = reader.ReadByte();
        string[] frames = new string[framesCount];
        for (int i = 0; i < framesCount; i++)
            frames[i] = reader.ReadString();

        return new(fps, loop, category, prefix, frames);
    }
}
