using static Celeste.Mod.MiaoNet.EditorUI;

namespace Celeste.Mod.MiaoNet;

internal sealed class EmoteRoster : EditorControl
{
    private readonly List<EmoteEditorDraft> drafts = [];
    private readonly Dictionary<EmoteEditorDraft, MTexture[]> bindings = [];
    private readonly EditorScroll scroll = new(RosterLayout.ListArea, RosterLayout.VisibleRows);
    private readonly EditorButton animation;
    private readonly EditorButton text;
    private readonly Action enter;
    private readonly Action requestDelete;
    private int index;
    private bool onAdd;
    private bool addText;
    private bool onDelete;
    public EmoteEditorDraft? Current => drafts.Count == 0 ? null : drafts[index];
    public EditorControl Target => onAdd || Current is null ? (addText ? text : animation)
        : ((RosterRow)scroll.Children[index - scroll.First]).Target(onDelete);

    public EmoteRoster(MiaoNetModuleSettings settings, Action enter, Action requestDelete)
    {
        this.enter = enter;
        this.requestDelete = requestDelete;
        animation = new(RosterLayout.AddAnimation, "+ " + Local("animation"), () => AddDraft(true));
        text = new(RosterLayout.AddText, "+ " + Local("text"), () => AddDraft(false));
        Children.AddRange([animation, text, scroll]);
        for (int i = 0; i < settings.Emotes.Count; i++)
        {
            var draft = EmoteEditorDraft.Load(settings.Emotes[i]);
            drafts.Add(draft);
            var binding = settings.EmoteButtons.ElementAtOrDefault(i)?.Binding;
            if (binding is not null)
                bindings[draft] = binding.Keyboard.Select(k => Input.GuiKey(k))
                    .Concat(binding.Mouse.Select(m => Input.GuiMouseButton(m))).ToArray();
        }
        for (int slot = 0; slot < RosterLayout.VisibleRows; slot++)
            scroll.Children.Add(new RosterRow(this, slot));
        scroll.Changed = BindRows;
        scroll.Reset(drafts.Count);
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
        drafts.Add(new(sprite));
        scroll.Reset(drafts.Count, drafts.Count - RosterLayout.VisibleRows);
        Select(drafts.Count - 1, false);
    }

    private void Select(int position, bool delete)
    {
        index = position;
        onAdd = false;
        onDelete = delete;
        if (delete)
            requestDelete();
        else
            enter();
    }

    public void Delete()
    {
        bindings.Remove(drafts[index]);
        drafts.RemoveAt(index);
        index = Math.Min(index, Math.Max(0, drafts.Count - 1));
        onDelete = false;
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
            onDelete = false;
            if (command is EditorCommand.Left or EditorCommand.Right)
                addText = command == EditorCommand.Right;
        }
        else
        {
            index = row - 1;
            if (command is EditorCommand.Left or EditorCommand.Right)
                onDelete = command == EditorCommand.Right;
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
        private readonly EditorButton delete;

        public RosterRow(EmoteRoster roster, int slot) : base(RosterLayout.Row(slot))
        {
            this.roster = roster;
            item = new(Bounds) { FocusGroup = this, Activate = () => roster.Select(Index, false), Paint = DrawItem };
            delete = new(RosterLayout.Delete(Bounds), "x", () => roster.Select(Index, true)) { FocusGroup = this };
            Children.AddRange([item, delete]);
        }

        public EditorControl Target(bool onDelete) => onDelete ? delete : item;

        public void Bind(int index)
        {
            Visible = index < roster.drafts.Count;
            Index = item.Index = delete.Index = index;
        }

        protected override void DrawContent(EditorUI ui, Rectangle area)
        {
            bool selected = Index == roster.index;
            if (selected || item.Focused)
            {
                Rectangle shade = Bounds;
                if (ui.Keyboard)
                    shade.Width = delete.Bounds.Right - shade.Left;
                float opacity = (selected ? 0.4f : 0f) + (!ui.Keyboard && item.Focused ? 0.22f : 0f);
                ui.Shade(shade, Color.Black * opacity);
                ui.Shade(EditorLayout.Indicator(area), ui.ItemColor(selected, item.Focused || ui.Keyboard && delete.Focused));
            }
            if (roster.bindings.TryGetValue(roster.drafts[Index], out var icons))
                for (int j = 0; j < icons.Length; j++)
                    ui.Texture(RosterLayout.Binding(area, j, icons.Length), icons[j]);
        }

        private void DrawItem(EditorUI ui, Rectangle area)
        {
            var draft = roster.drafts[Index];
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
