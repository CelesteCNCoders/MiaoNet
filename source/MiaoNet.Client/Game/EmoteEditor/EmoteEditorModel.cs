namespace Celeste.Mod.MiaoNet;

internal sealed record EmoteEditorEntry(EmoteDraft Draft, EmoteHotkey Hotkey);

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
            AddEntry(EmoteDraft.Load(entry.Content), new EmoteHotkey(entry.Key, entry.Mouse));
        SelectedIndex = entries.Count == 0 ? -1 : 0;
    }

    private void MarkDirty() => IsDirty = true;

    private void AddEntry(EmoteDraft draft, EmoteHotkey hotkey)
    {
        draft.Changed += MarkDirty;
        hotkey.Changed += MarkDirty;
        entries.Add(new(draft, hotkey));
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
        AddEntry(new EmoteDraft(sprite), new EmoteHotkey());
        SelectedIndex = entries.Count - 1;
        MarkDirty();
    }

    public void DeleteCurrent()
    {
        if (CurrentEntry is not { } entry)
            return;
        entry.Draft.Changed -= MarkDirty;
        entry.Hotkey.Changed -= MarkDirty;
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
