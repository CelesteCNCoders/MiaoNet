using Microsoft.Xna.Framework.Input;
using static Celeste.Mod.MiaoNet.EditorUI;

namespace Celeste.Mod.MiaoNet;

internal sealed class EmoteRoster : EditorControl
{
    private readonly EmoteEditorModel model;
    private readonly Action remap;
    private readonly EditorScroll draftList = new(RosterLayout.ListArea, RosterLayout.VisibleRows);
    private readonly EditorButton addAnimationButton;
    private readonly EditorButton addTextButton;
    private readonly Action enter;
    private readonly Action requestDelete;
    private bool isOnAddRow;
    private bool isAddTextSelected;
    private int column;

    public EditorControl NavigationTarget => isOnAddRow || model.CurrentDraft is null
        ? (isAddTextSelected ? addTextButton : addAnimationButton)
        : draftList.Children[model.SelectedIndex - draftList.First].Children[column];

    public EmoteRoster(EmoteEditorModel model, Action enter, Action remap, Action requestDelete)
    {
        this.model = model;
        this.remap = remap;
        this.enter = enter;
        this.requestDelete = requestDelete;
        addAnimationButton = new(RosterLayout.AddAnimation, "+ " + Local("animation"), () => AddDraft(true));
        addTextButton = new(RosterLayout.AddText, "+ " + Local("text"), () => AddDraft(false));
        Children.AddRange([addAnimationButton, addTextButton, draftList]);
        for (int slot = 0; slot < RosterLayout.VisibleRows; slot++)
            draftList.Children.Add(new RosterRow(this, slot));
        draftList.Changed = BindRows;
        draftList.Reset(model.Entries.Count);
    }

    private void BindRows()
    {
        int i = draftList.First;
        foreach (RosterRow row in draftList.Children)
            row.Bind(i++);
    }

    private void AddDraft(bool sprite)
    {
        isAddTextSelected = !sprite;
        model.Add(sprite);
        draftList.Reset(model.Entries.Count, model.Entries.Count - RosterLayout.VisibleRows);
        ActivateColumn(0);
    }

    private void Select(int position, int target)
    {
        model.Select(position);
        ActivateColumn(target);
    }

    private void ActivateColumn(int target)
    {
        isOnAddRow = false;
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
        model.DeleteCurrent();
        column = 0;
        draftList.Reset(model.Entries.Count, draftList.First);
    }

    public bool Navigate(EditorCommand command)
    {
        int currentRow = isOnAddRow ? 0 : model.SelectedIndex + 1;
        int row = EditorNavigation.Move(currentRow, model.Entries.Count + 1, RosterLayout.VisibleRows, command, wrap: true);
        isOnAddRow = row == 0;
        if (isOnAddRow)
        {
            column = 0;
            if (command is EditorCommand.Left or EditorCommand.Right)
                isAddTextSelected = command == EditorCommand.Right;
            return false;
        }
        bool selectionChanged = model.Select(row - 1);
        if (command is EditorCommand.Left or EditorCommand.Right)
            column = Math.Clamp(column + (command == EditorCommand.Left ? -1 : 1), 0, 2);
        draftList.First = EditorNavigation.Reveal(draftList.First, model.SelectedIndex, RosterLayout.VisibleRows);
        return selectionChanged;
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
            Visible = index < roster.model.Entries.Count;
            Index = item.Index = binding.Index = delete.Index = index;
        }

        protected override void DrawContent(EditorUI ui, Rectangle area)
        {
            bool selected = Index == roster.model.SelectedIndex;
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
            var entry = roster.model.Entries[Index].Binding;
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
            var draft = roster.model.Entries[Index].Draft;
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
