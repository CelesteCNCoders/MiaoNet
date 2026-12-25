namespace Celeste.Mod.MiaoNet;

internal static class EditorNavigation
{
    public static int SwitchRegion(int current, int count, EditorCommand command)
        => (current + (command == EditorCommand.Previous ? -1 : 1) + count) % count;

    public static int Move(int index, int count, int page, EditorCommand command, int columns = 1, bool wrap = false)
    {
        if (count == 0)
            return 0;
        int last = count - 1;
        int row = index / columns;
        int lastRow = last / columns;
        return command switch
        {
            EditorCommand.First => 0,
            EditorCommand.Last => last,
            EditorCommand.PageUp => Math.Max(0, index - page * columns),
            EditorCommand.PageDown => Math.Min(last, index + page * columns),
            EditorCommand.Up when row == 0 => wrap ? last : index,
            EditorCommand.Down when row == lastRow => wrap ? 0 : index,
            EditorCommand.Up => index - columns,
            EditorCommand.Down => Math.Min(last, index + columns),
            EditorCommand.Left when index % columns != 0 => index - 1,
            EditorCommand.Right when index % columns < columns - 1 => Math.Min(last, index + 1),
            _ => index
        };
    }

    public static int Reveal(int first, int index, int visible)
        => Math.Clamp(first, index - visible + 1, index);
}
