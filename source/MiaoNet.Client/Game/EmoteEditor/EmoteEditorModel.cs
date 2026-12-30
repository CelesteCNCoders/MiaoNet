namespace Celeste.Mod.MiaoNet;

internal sealed record EmoteEditorEntry(EmoteDraft Draft, EmoteSettings Hotkey);

internal readonly record struct EmoteSaveResult(List<EmoteSettings> Entries, int EmptyCount, int? InvalidIndex = null);

internal sealed class EmoteEditorModel
{
    private readonly List<EmoteEditorEntry> entries = [];

    public IReadOnlyList<EmoteEditorEntry> Entries => entries;
    public int SelectedIndex { get; private set; }
    public EmoteEditorEntry? CurrentEntry => SelectedIndex < 0 ? null : entries[SelectedIndex];
    public EmoteDraft? CurrentDraft => CurrentEntry?.Draft;
    public bool IsDirty { get; private set; }

    public EmoteEditorModel(IEnumerable<EmoteSettings> settings)
    {
        foreach (var entry in settings)
        {
            var hotkey = new EmoteSettings { Key = entry.Key, Mouse = entry.Mouse };
            AddEntry(new(EmoteDraft.Load(entry.Content), hotkey));
        }
        SelectedIndex = entries.Count == 0 ? -1 : 0;
    }

    public void MarkDirty() => IsDirty = true;

    private void AddEntry(EmoteEditorEntry entry)
    {
        entry.Draft.Changed += MarkDirty;
        entries.Add(entry);
    }

    public bool Select(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, entries.Count);
        if (SelectedIndex == index)
            return false;
        SelectedIndex = index;
        return true;
    }

    public void Add(bool sprite)
    {
        AddEntry(new(new EmoteDraft(sprite), new EmoteSettings()));
        SelectedIndex = entries.Count - 1;
        MarkDirty();
    }

    public void DeleteCurrent()
    {
        if (CurrentEntry is not { } entry)
            return;
        entry.Draft.Changed -= MarkDirty;
        entries.RemoveAt(SelectedIndex);
        SelectedIndex = Math.Min(SelectedIndex, entries.Count - 1);
        MarkDirty();
    }

    public EmoteSaveResult PrepareSave()
    {
        List<EmoteSettings> saved = [];
        int emptyCount = 0;
        for (int i = 0; i < entries.Count; i++)
        {
            var (draft, hotkey) = entries[i];
            if (draft.IsEmpty)
            {
                emptyCount++;
                continue;
            }
            if (!draft.TryEncode(out string content))
                return new([], emptyCount, i);
            saved.Add(new EmoteSettings { Content = content, Key = hotkey.Key, Mouse = hotkey.Mouse });
        }
        return new(saved, emptyCount);
    }
}
