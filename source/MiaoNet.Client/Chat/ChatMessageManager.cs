namespace Celeste.Mod.MiaoNet;

internal sealed class ChatChannelTab
{
    public int Id { get; }

    public string Title { get; }

    public bool EnabledInGlobal { get; internal set; }

    public ChatChannelTab(int id, string title, bool enabledInGlobal = true)
    {
        Id = id;
        Title = title;
        EnabledInGlobal = enabledInGlobal;
    }
}

internal sealed class ChatMessageManager
{
    private readonly record struct ChatLogEntry(ChatItem Item, int? ChannelId);

    // the line a fold key currently folds into
    private sealed class FoldEntry
    {
        public ChatItem Item { get; set; }
        public DateTime FirstTime { get; }
        public DateTime LastTime { get; set; }

        public FoldEntry(ChatItem item, DateTime time)
        {
            Item = item;
            FirstTime = time;
            LastTime = time;
        }
    }

    private int activeTabIndex = -1;
    private readonly List<ChatLogEntry> entries = new();
    private readonly List<ChatChannelTab> channels = new();
    private readonly Dictionary<int, ChatChannelTab> channelsById = new();
    private readonly Dictionary<string, FoldEntry> foldEntries = new();

    private int revision;
    private int allViewRevision = -1;
    private readonly List<ChatItem> allViewCache = new();
    private int globalViewRevision = -1;
    private readonly List<ChatItem> globalViewCache = new();
    private int activeViewRevision = -1;
    private int activeViewCachedTabIndex = int.MinValue;
    private readonly List<ChatItem> activeViewCache = new();

    public int ActiveTabIndex => activeTabIndex;

    public int? ActiveChannelId => activeTabIndex < 0 ? null : channels[activeTabIndex].Id;

    public IReadOnlyList<ChatChannelTab> Channels => channels;

    public List<ChatItem> AllChatLog => GetAllView();

    public List<ChatItem> GlobalChatLog => GetGlobalView();

    public List<ChatItem> ActiveChatLog => activeTabIndex < 0 ? GetGlobalView() : GetActiveChannelView();

    public void AddChannel(int id, string title, bool enabledInGlobal = true)
    {
        if (channelsById.ContainsKey(id))
            return;

        var tab = new ChatChannelTab(id, title, enabledInGlobal);
        channels.Add(tab);
        channelsById[id] = tab;
        revision++;
    }

    public void SetChannelEnabledInGlobal(int channelId, bool enabled)
    {
        if (!channelsById.TryGetValue(channelId, out var channel))
            return;

        if (channel.EnabledInGlobal == enabled)
            return;

        channel.EnabledInGlobal = enabled;
        revision++;
    }

    public void CycleTabForward()
        => CycleTab(-1);

    public void CycleTabBackward()
        => CycleTab(1);

    private void CycleTab(int offset)
    {
        int totalTabs = channels.Count + 1;
        activeTabIndex = (((activeTabIndex + 1 + offset) % totalTabs) + totalTabs) % totalTabs - 1;
    }

    public void SelectGlobalTab() => activeTabIndex = -1;

    public void AddLocalChat(ChatText text)
        => AppendEntry(new ChatItem(text), null);

    // Add to all tabs when channelId == null (system/announcement/private/local messages).
    // With a foldKey, a repeat within FoldWindowSeconds replaces the old line at the bottom
    // with foldedText and a bumped RepeatCount.
    public void AddChatMessage(
        DateTime dateTime,
        ChatText text,
        int? channelId,
        string? foldKey = null,
        ChatText? foldedText = null
    )
    {
        if (foldKey is null || foldedText is null)
        {
            AppendEntry(new ChatItem(dateTime, text), channelId);
            return;
        }

        if (foldEntries.TryGetValue(foldKey, out var entry)
            && (dateTime - entry.LastTime).TotalSeconds <= MiaoNetModule.Settings.FoldWindowSeconds)
        {
            RemoveEntry(entry.Item);
            var folded = new ChatItem(entry.FirstTime, foldedText)
            {
                RepeatCount = entry.Item.RepeatCount + 1
            };
            AppendEntry(folded, channelId);
            entry.Item = folded;
            entry.LastTime = dateTime;
            return;
        }

        var message = new ChatItem(dateTime, text);
        AppendEntry(message, channelId);
        PruneFoldEntries(dateTime);
        foldEntries[foldKey] = new FoldEntry(message, dateTime);
    }

    private void AppendEntry(ChatItem message, int? channelId)
    {
        entries.Add(new ChatLogEntry(message, channelId));
        revision++;
    }

    private void RemoveEntry(ChatItem item)
    {
        for (int i = entries.Count - 1; i >= 0; i--)
        {
            if (ReferenceEquals(entries[i].Item, item))
            {
                entries.RemoveAt(i);
                revision++;
                return;
            }
        }
    }

    private List<ChatItem> GetAllView()
    {
        if (allViewRevision != revision)
        {
            allViewCache.Clear();
            foreach (var entry in entries)
                allViewCache.Add(entry.Item);
            allViewRevision = revision;
        }
        return allViewCache;
    }

    private List<ChatItem> GetGlobalView()
    {
        if (globalViewRevision != revision)
        {
            globalViewCache.Clear();
            foreach (var entry in entries)
            {
                if (entry.ChannelId is null
                    || !channelsById.TryGetValue(entry.ChannelId.Value, out var channel)
                    || channel.EnabledInGlobal)
                {
                    globalViewCache.Add(entry.Item);
                }
            }
            globalViewRevision = revision;
        }
        return globalViewCache;
    }

    private List<ChatItem> GetActiveChannelView()
    {
        if (activeViewRevision != revision || activeViewCachedTabIndex != activeTabIndex)
        {
            activeViewCache.Clear();
            int targetChannelId = channels[activeTabIndex].Id;
            foreach (var entry in entries)
            {
                if (entry.ChannelId is null || entry.ChannelId.Value == targetChannelId)
                    activeViewCache.Add(entry.Item);
            }
            activeViewRevision = revision;
            activeViewCachedTabIndex = activeTabIndex;
        }
        return activeViewCache;
    }

    // keep fold entries from growing without bound in a long session
    private const int PruneThreshold = 128;
    private const double PruneIntervalSeconds = 30;
    private DateTime lastPruneTime = DateTime.MinValue;

    // sweep only at most once per PruneIntervalSeconds, and never on small dicts,
    // so a unique-message flood can't rescan the whole dict on every insert
    private void PruneFoldEntries(DateTime now)
    {
        if (foldEntries.Count <= PruneThreshold
            || (now - lastPruneTime).TotalSeconds < PruneIntervalSeconds)
            return;

        lastPruneTime = now;
        DateTime cutoff = now.AddSeconds(-Math.Max(MiaoNetModule.Settings.FoldWindowSeconds * 6, 120));
        foreach (var pair in foldEntries.Where(p => p.Value.LastTime < cutoff).ToList())
            foldEntries.Remove(pair.Key);
    }

    public void CleanUp()
    {
        CleanHistory();
        channels.Clear();
        channelsById.Clear();
        activeTabIndex = -1;
    }

    public void CleanHistory()
    {
        entries.Clear();
        foldEntries.Clear();
        revision++;
    }
}
