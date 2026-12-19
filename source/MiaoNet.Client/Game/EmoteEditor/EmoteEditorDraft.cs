using MiaoNet.Shared;

namespace Celeste.Mod.MiaoNet;

internal sealed class EmoteEditorDraft
{
    public bool IsSprite { get; }
    public string Text { get; set; } = string.Empty;
    public EmoteAtlasCategory Category { get; set; } = EmoteAtlasCategory.Portrait;
    public int Fps { get; set; } = EmoteData.DefaultFps;
    public bool Loop { get; set; } = true;
    public List<string> Frames { get; } = [];

    public EmoteEditorDraft(bool sprite)
    {
        IsSprite = sprite;
    }

    public EmoteData ToEmoteData()
    {
        int length = Math.Max(0, Frames.Max(frame => frame.Length) - byte.MaxValue);
        string prefix = Frames[0][..length];
        string[] frames = Frames.Select(frame => frame[length..]).ToArray();
        return new(checked((ushort)Fps), Loop, Category, prefix, frames);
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
        Frames.RemoveAt(index);
        Frames.InsertRange(index, group);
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

    public static EmoteEditorDraft Load(string content)
    {
        if (!EmoteData.TryParse(content, out var data))
            return new(false) { Text = content };

        var draft = new EmoteEditorDraft(true)
        {
            Category = data.Category,
            Fps = data.Fps,
            Loop = data.Loop
        };
        foreach (string frame in data.Frames)
            draft.Frames.Add(data.Prefix + frame);
        return draft;
    }
}
