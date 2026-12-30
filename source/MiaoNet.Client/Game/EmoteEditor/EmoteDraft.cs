using System.Globalization;
using System.Text;
using MiaoNet.Shared;

namespace Celeste.Mod.MiaoNet;

internal sealed class EmoteDraft
{
    private readonly List<string> frames = [];

    public event Action? Changed;

    public bool IsSprite { get; }
    public EmoteAtlasCategory Category { get; private set; } = EmoteAtlasCategory.Portrait;
    public IReadOnlyList<string> Frames => frames;
    public bool IsAtFrameLimit => frames.Count >= byte.MaxValue;
    public bool IsEmpty => IsSprite ? Frames.Count == 0 : string.IsNullOrWhiteSpace(Text);

    public string Text
    {
        get;
        set
        {
            if (field == value)
                return;
            field = value;
            Changed?.Invoke();
        }
    } = string.Empty;

    public int Fps
    {
        get;
        set
        {
            if (field == value)
                return;
            field = value;
            Changed?.Invoke();
        }
    } = EmoteData.DefaultFps;

    public bool Loop
    {
        get;
        set
        {
            if (field == value)
                return;
            field = value;
            Changed?.Invoke();
        }
    } = true;

    public EmoteDraft(bool sprite)
    {
        IsSprite = sprite;
    }

    public void ChangeCategory(EmoteAtlasCategory category)
    {
        if (Category == category)
            return;
        Category = category;
        frames.Clear();
        Changed?.Invoke();
    }

    public void AppendFrame(string key)
    {
        frames.Add(key);
        Changed?.Invoke();
    }

    public void RemoveFrame(int index)
    {
        frames.RemoveAt(index);
        Changed?.Invoke();
    }

    public void SwapFrames(int first, int second)
    {
        if (frames[first] == frames[second])
            return;
        (frames[first], frames[second]) = (frames[second], frames[first]);
        Changed?.Invoke();
    }

    public EmoteData ToEmoteData()
    {
        int length = Math.Max(0, Frames.Max(frame => frame.Length) - byte.MaxValue);
        string prefix = Frames[0][..length];
        string[] suffixes = Frames.Select(frame => frame[length..]).ToArray();
        return new(checked((ushort)Fps), Loop, Category, prefix, suffixes);
    }

    public bool TryEncode(out string content)
    {
        content = string.Empty;
        if (!IsSprite)
        {
            content = Text;
            return true;
        }

        if (Frames.Count is 0 or > byte.MaxValue || Fps is < 0 or > ushort.MaxValue)
            return false;

        char category = Category switch
        {
            EmoteAtlasCategory.Portrait => 'p',
            EmoteAtlasCategory.Gui => 'i',
            EmoteAtlasCategory.Gameplay => 'g',
            _ => '\0'
        };
        if (category == '\0')
            return false;

        foreach (string frame in Frames)
        {
            if (frame.Any(char.IsWhiteSpace))
                return false;
        }

        string fps = Fps == EmoteData.DefaultFps ? string.Empty : Fps.ToString(CultureInfo.InvariantCulture);
        var encoded = new StringBuilder().Append(category).Append(fps).Append(':');
        if (Frames.Count == 1)
        {
            encoded.Append(Frames[0]);
        }
        else
        {
            int prefixLength = Frames[0].Length;
            for (int i = 1; i < Frames.Count; i++)
                prefixLength = Frames[0].AsSpan(0, prefixLength).CommonPrefixLength(Frames[i]);

            int shortestFrameLength = Frames.Min(frame => frame.Length);
            prefixLength = Math.Min(prefixLength, shortestFrameLength - 1);
            if (prefixLength < 0)
                return false;

            int longestSuffixLength = Frames.Max(frame => frame.Length - prefixLength);
            if (longestSuffixLength > byte.MaxValue)
                return false;

            if (Loop && Frames[^1].Length - prefixLength == 1 && Frames[^1][prefixLength] == '!')
            {
                if (prefixLength == 0 || longestSuffixLength == byte.MaxValue)
                    return false;
                prefixLength--;
            }

            encoded.Append(Frames[0], 0, prefixLength);
            foreach (string frame in Frames)
                encoded.Append(' ').Append(frame, prefixLength, frame.Length - prefixLength);
        }

        if (!Loop)
            encoded.Append(" !");
        content = encoded.ToString();
        return true;
    }

    public bool CanSplit(int index, IReadOnlyList<string> group)
    {
        if (group.Count < 2 || Frames.Count - 1 + group.Count > byte.MaxValue)
            return false;

        int longest = 0;
        int shared = group[0].Length;
        for (int i = 0; i < Frames.Count + group.Count; i++)
        {
            if (i == index)
                continue;
            string key = i < Frames.Count ? Frames[i] : group[i - Frames.Count];
            longest = Math.Max(longest, key.Length);
            if (shared > 0)
                shared = group[0].AsSpan(0, shared).CommonPrefixLength(key);
        }
        return longest - shared <= byte.MaxValue;
    }

    public void Split(int index, IReadOnlyList<string> group)
    {
        frames.RemoveAt(index);
        frames.InsertRange(index, group);
        Changed?.Invoke();
    }

    // Only the suffix is limited to 255 characters, not the full atlas key.
    public bool CanAppend(string key)
    {
        foreach (string frame in Frames)
        {
            int length = Math.Max(frame.Length, key.Length) - byte.MaxValue;
            if (length > 0 && frame.AsSpan().CommonPrefixLength(key) < length)
                return false;
        }
        return true;
    }

    public static EmoteDraft Load(string content)
    {
        if (!EmoteData.TryParse(content, out var data))
            return new(false) { Text = content };

        var draft = new EmoteDraft(true)
        {
            Category = data.Category,
            Fps = data.Fps,
            Loop = data.Loop
        };
        foreach (string frame in data.Frames)
            draft.AppendFrame(data.Prefix + frame);
        return draft;
    }
}
