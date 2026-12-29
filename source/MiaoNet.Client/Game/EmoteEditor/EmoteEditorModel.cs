namespace Celeste.Mod.MiaoNet;

internal sealed record EmoteEditorEntry(EmoteEditorDraft Draft, EmoteSettings Binding);

internal readonly record struct EmoteSaveResult(List<EmoteSettings> Entries, int EmptyCount, int? InvalidIndex = null);

internal sealed class EmoteEditorModel
{
    private readonly List<EmoteEditorEntry> entries = [];

    public IReadOnlyList<EmoteEditorEntry> Entries => entries;
    public int SelectedIndex { get; private set; }
    public EmoteEditorEntry? CurrentEntry => SelectedIndex < 0 ? null : entries[SelectedIndex];
    public EmoteEditorDraft? CurrentDraft => CurrentEntry?.Draft;
    public bool IsDirty { get; private set; }

    public EmoteEditorModel(IEnumerable<EmoteSettings> settings)
    {
        foreach (var entry in settings)
        {
            var binding = new EmoteSettings { Key = entry.Key, Mouse = entry.Mouse };
            entries.Add(new(EmoteEditorDraft.Load(entry.Content), binding));
        }
        SelectedIndex = entries.Count == 0 ? -1 : 0;
    }

    public void MarkDirty() => IsDirty = true;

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
        entries.Add(new(new EmoteEditorDraft(sprite), new EmoteSettings()));
        SelectedIndex = entries.Count - 1;
        MarkDirty();
    }

    public void DeleteCurrent()
    {
        if (CurrentEntry is null)
            return;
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
            var (draft, binding) = entries[i];
            if (draft.IsEmpty)
            {
                emptyCount++;
                continue;
            }
            if (!draft.TryEncode(out string content))
                return new([], emptyCount, i);
            saved.Add(new EmoteSettings { Content = content, Key = binding.Key, Mouse = binding.Mouse });
        }
        return new(saved, emptyCount);
    }
}
