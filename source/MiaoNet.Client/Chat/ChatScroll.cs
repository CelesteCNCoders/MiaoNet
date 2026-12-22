namespace Celeste.Mod.MiaoNet;

internal sealed class ChatScroll<T>
{
    private readonly Func<T, float> height;
    private int? anchor;

    public bool IsAtBottom => anchor is null;
    public float Offset { get; private set; }
    public int BottomIndex(int count) => anchor ?? count - 1;

    public ChatScroll(Func<T, float> height)
    {
        this.height = height;
    }

    public void Reset()
    {
        anchor = null;
        Offset = 0f;
    }

    public void Remove(int index)
    {
        if (index == anchor)
            Offset = 0f;
        if (index <= anchor)
            anchor = anchor == 0 ? 0 : anchor - 1;
    }

    // Return false at a boundary so the caller can discard any remaining momentum.
    public bool Move(IReadOnlyList<T> items, float delta, float viewport)
    {
        if (items.Count == 0 || (IsAtBottom && delta <= 0f))
        {
            Reset();
            return false;
        }

        int index = BottomIndex(items.Count);
        float offset = Offset + delta;
        while (index > 0 && offset >= height(items[index]))
            offset -= height(items[index--]);

        float missing = viewport + offset;
        for (int i = index; i >= 0 && missing > 0f; i--)
            missing -= height(items[i]);
        if (missing > 0f)
            offset -= missing;

        while (offset < 0f && index < items.Count - 1)
            offset += height(items[++index]);
        if (index == items.Count - 1 && offset <= 0f)
        {
            Reset();
            return false;
        }
        anchor = index;
        Offset = offset;
        return missing <= 0f;
    }
}
