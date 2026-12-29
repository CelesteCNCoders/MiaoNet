using Microsoft.Xna.Framework.Input;
using static Celeste.Mod.MiaoNet.EditorUI;

namespace Celeste.Mod.MiaoNet;

internal sealed class EmoteRoster : EditorControl
{
    private readonly List<(EmoteEditorDraft Draft, EmoteSettings Entry)> drafts = [];
    private readonly Action remap;
    private readonly Action changed;
    private readonly EditorScroll scroll = new(RosterLayout.ListArea, RosterLayout.VisibleRows);
    private readonly EditorButton animation;
    private readonly EditorButton text;
    private readonly Action enter;
    private readonly Action requestDelete;
    private int index;
    private bool onAdd;
    private bool addText;
    private int column;
    public EmoteEditorDraft? Current => drafts.Count == 0 ? null : drafts[index].Draft;
    public EmoteSettings CurrentEntry => drafts[index].Entry;
    public EditorControl NavigationTarget => onAdd || Current is null ? (addText ? text : animation)
        : scroll.Children[index - scroll.First].Children[column];

    public EmoteRoster(MiaoNetModuleSettings settings, Action enter, Action remap, Action requestDelete, Action changed)
    {
        this.remap = remap;
        this.changed = changed;
        this.enter = enter;
        this.requestDelete = requestDelete;
        animation = new(RosterLayout.AddAnimation, "+ " + Local("animation"), () => AddDraft(true));
        text = new(RosterLayout.AddText, "+ " + Local("text"), () => AddDraft(false));
        Children.AddRange([animation, text, scroll]);
        foreach (var entry in settings.EmoteEntries)
            drafts.Add((EmoteEditorDraft.Load(entry.Content), new EmoteSettings { Key = entry.Key, Mouse = entry.Mouse }));
        for (int slot = 0; slot < RosterLayout.VisibleRows; slot++)
            scroll.Children.Add(new RosterRow(this, slot));
        scroll.Changed = BindRows;
        scroll.Reset(drafts.Count);
    }

    public int PrepareSave(out List<EmoteSettings> entries, out int empty)
    {
        entries = [];
        empty = 0;
        for (int i = 0; i < drafts.Count; i++)
        {
            var (draft, entry) = drafts[i];
            if (draft.IsEmpty)
            {
                empty++;
                continue;
            }
            if (!draft.TryEncode(out string content))
                return i;
            entry.Content = content;
            entries.Add(entry);
        }
        return -1;
    }

    private void BindRows()
    {
        int i = scroll.First;
        foreach (RosterRow row in scroll.Children)
            row.Bind(i++);
    }

    private void AddDraft(bool sprite)
    {
        addText = !sprite;
        drafts.Add((new(sprite), new()));
        changed();
        scroll.Reset(drafts.Count, drafts.Count - RosterLayout.VisibleRows);
        Select(drafts.Count - 1, 0);
    }

    private void Select(int position, int target)
    {
        index = position;
        onAdd = false;
        column = target;
        switch (column)
        {
            case 0: enter(); break;
            case 1: remap(); break;
            case 2: requestDelete(); break;
        }
    }

    public void Delete()
    {
        changed();
        drafts.RemoveAt(index);
        index = Math.Min(index, Math.Max(0, drafts.Count - 1));
        column = 0;
        scroll.Reset(drafts.Count, scroll.First);
    }

    public bool Navigate(EditorCommand command)
    {
        int old = index;
        int row = EditorNavigation.Move(onAdd || Current is null ? 0 : index + 1, drafts.Count + 1,
            RosterLayout.VisibleRows, command, wrap: true);
        onAdd = row == 0;
        if (onAdd)
        {
            column = 0;
            if (command is EditorCommand.Left or EditorCommand.Right)
                addText = command == EditorCommand.Right;
        }
        else
        {
            index = row - 1;
            if (command is EditorCommand.Left or EditorCommand.Right)
                column = Math.Clamp(column + (command == EditorCommand.Left ? -1 : 1), 0, 2);
            scroll.First = EditorNavigation.Reveal(scroll.First, index, RosterLayout.VisibleRows);
        }
        return old != index;
    }

    protected override void DrawContent(EditorUI ui, Rectangle area)
        => ui.Heading(RosterLayout.Left, RosterLayout.Width, Local("roster"));

    private sealed class RosterRow : EditorControl
    {
        private readonly EmoteRoster roster;
        private readonly EditorControl item;
        private readonly EditorControl binding;
        private readonly EditorButton delete;

        public RosterRow(EmoteRoster roster, int slot) : base(RosterLayout.Row(slot))
        {
            this.roster = roster;
            item = new(Bounds) { FocusGroup = this, Activate = () => roster.Select(Index, 0), Paint = DrawItem };
            binding = new(RosterLayout.Binding(Bounds)) { FocusGroup = this, Activate = () => roster.Select(Index, 1), Paint = DrawBinding };
            delete = new(RosterLayout.Delete(Bounds), "x", () => roster.Select(Index, 2)) { FocusGroup = this };
            Children.AddRange([item, binding, delete]);
        }

        public void Bind(int index)
        {
            Visible = index < roster.drafts.Count;
            Index = item.Index = binding.Index = delete.Index = index;
        }

        protected override void DrawContent(EditorUI ui, Rectangle area)
        {
            bool selected = Index == roster.index;
            if (selected || item.Focused)
            {
                Rectangle shade = Bounds;
                if (ui.UseMenuNavigation)
                    shade.Width = delete.Bounds.Right - shade.Left;
                float opacity = (selected ? 0.4f : 0f) + (!ui.UseMenuNavigation && item.Focused ? 0.22f : 0f);
                ui.Shade(shade, Color.Black * opacity);
                ui.Shade(EditorLayout.Indicator(area),
                    ui.ItemColor(selected, item.Focused || ui.UseMenuNavigation && (binding.Focused || delete.Focused)));
            }
        }

        private void DrawBinding(EditorUI ui, Rectangle area)
        {
            var entry = roster.drafts[Index].Entry;
            Color color = binding.Focused ? ui.HoverColor : Color.White;
            if (entry.Key != Keys.None)
                ui.Texture(area, Input.GuiKey(entry.Key), color);
            else if (entry.Mouse.HasValue)
                ui.Texture(area, Input.GuiMouseButton(entry.Mouse.Value), color);
            else
                ui.Label(area, "-", color: color);
        }

        private void DrawItem(EditorUI ui, Rectangle area)
        {
            var draft = roster.drafts[Index].Draft;
            if (draft.IsSprite && draft.Frames.Count > 0)
                ui.FrameThumbnail(RosterLayout.Thumbnail(area), draft, 0);
            else
            {
                string name = draft.IsSprite ? Local("animation") : draft.Text.Length == 0 ? Local("text") : draft.Text;
                ui.Label(RosterLayout.Name(area), name, RosterLayout.NameScale, left: true);
            }
        }
    }
}
