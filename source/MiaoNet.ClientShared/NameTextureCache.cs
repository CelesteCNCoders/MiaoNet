namespace MiaoNet.ClientShared;

/// <summary>绘制阶段只读取缓存并排队。在下一帧开始时生成、淘汰和释放纹理。</summary>
internal sealed class NameTextureCache<TKey, TValue>(int maxCount, int pixelBudget)
    where TKey : notnull
    where TValue : class, IDisposable
{
    private sealed record Entry(TKey Key, TValue? Value, int Pixels);

    private readonly LinkedList<Entry> usage = new();
    private readonly Dictionary<TKey, LinkedListNode<Entry>> entries = [];
    private readonly Queue<TKey> pending = [];
    private readonly HashSet<TKey> queued = [];

    internal int Count => entries.Count;
    internal int PendingCount => pending.Count;
    internal int Pixels { get; private set; }

    internal TValue? FindOrQueue(TKey key)
    {
        if (entries.TryGetValue(key, out var node))
        {
            if (node != usage.First)
            {
                usage.Remove(node);
                usage.AddFirst(node);
            }
            return node.Value.Value;
        }

        if (pending.Count < maxCount && queued.Add(key))
            pending.Enqueue(key);
        return null;
    }

    internal void Prepare(int limit, Func<TKey, (TValue? Value, int Pixels)> create)
    {
        while (limit-- > 0 && pending.TryDequeue(out var key))
        {
            queued.Remove(key);
            var (value, pixels) = create(key);
            if (pixels > pixelBudget || pixels < 0)
            {
                value?.Dispose();
                value = null;
                pixels = 0;
            }

            while (usage.Last is { } last && (entries.Count >= maxCount || Pixels + pixels > pixelBudget))
            {
                usage.RemoveLast();
                entries.Remove(last.Value.Key);
                Pixels -= last.Value.Pixels;
                last.Value.Value?.Dispose();
            }
            // 空项也有数量上限，防止空白名称或过长文本每帧反复尝试生成。
            entries.Add(key, usage.AddFirst(new Entry(key, value, pixels)));
            Pixels += pixels;
        }
    }

    internal void Clear()
    {
        pending.Clear();
        queued.Clear();
        foreach (var item in usage)
            item.Value?.Dispose();
        usage.Clear();
        entries.Clear();
        Pixels = 0;
    }
}
