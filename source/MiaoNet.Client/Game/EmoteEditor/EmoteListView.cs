using Microsoft.Xna.Framework.Input;
using static Celeste.Mod.MiaoNet.EditorStrings;

namespace Celeste.Mod.MiaoNet;

internal enum EmoteListAction
{
    Edit, Rebind, Delete
}

internal sealed class EmoteListView : EditorControl
{
    private readonly EmoteEditorModel model;
    private readonly EditorScrollView draftList = new(EmoteListLayout.ListArea, EmoteListLayout.VisibleRows);
    private readonly EditorButton addAnimationButton;
    private readonly EditorButton addTextButton;
    private bool isOnAddRow;
    private bool isAddTextSelected;
    private int column;

    public event Action<int>? SelectionRequested;
    public event Action<int, EmoteListAction>? ItemActivated;
    public event Action<bool>? AddRequested;

    public EditorControl NavigationTarget => isOnAddRow
        ? (isAddTextSelected ? addTextButton : addAnimationButton)
        : draftList.Children[model.SelectedIndex - draftList.First].Children[column];

    public EmoteListView(EmoteEditorModel model)
    {
        this.model = model;
        addAnimationButton = new(EmoteListLayout.AddAnimation, "+ " + Local("animation"), () => RequestAdd(sprite: true));
        addTextButton = new(EmoteListLayout.AddText, "+ " + Local("text"), () => RequestAdd(sprite: false));
        Children.AddRange([addAnimationButton, addTextButton, draftList]);
        for (int slot = 0; slot < EmoteListLayout.VisibleRows; slot++)
            draftList.Children.Add(new EmoteListRow(this, slot));
        draftList.Changed += BindRows;
        RefreshEntries();
    }

    private void BindRows()
    {
        int i = draftList.First;
        foreach (EmoteListRow row in draftList.Children)
            row.Bind(i++);
    }

    private void RequestAdd(bool sprite)
    {
        isAddTextSelected = !sprite;
        AddRequested?.Invoke(sprite);
    }

    private void ActivateItem(int index, EmoteListAction action)
    {
        isOnAddRow = false;
        column = (int)action;
        ItemActivated?.Invoke(index, action);
    }

    public void RefreshEntries()
    {
        isOnAddRow = model.CurrentEntry is null;
        column = 0;
        int first = isOnAddRow ? 0
            : EditorNavigation.Reveal(draftList.First, model.SelectedIndex, EmoteListLayout.VisibleRows);
        draftList.Reset(model.Entries.Count, first);
    }

    public void Navigate(EditorCommand command)
    {
        int currentRow = isOnAddRow ? 0 : model.SelectedIndex + 1;
        int row = EditorNavigation.Move(currentRow, model.Entries.Count + 1, EmoteListLayout.VisibleRows, command, wrap: true);
        isOnAddRow = row == 0;
        if (isOnAddRow)
        {
            column = 0;
            if (command is EditorCommand.Left or EditorCommand.Right)
                isAddTextSelected = command == EditorCommand.Right;
            return;
        }

        if (command is EditorCommand.Left or EditorCommand.Right)
            column = Math.Clamp(column + (command == EditorCommand.Left ? -1 : 1), 0, 2);
        int index = row - 1;
        draftList.First = EditorNavigation.Reveal(draftList.First, index, EmoteListLayout.VisibleRows);
        if (row != currentRow)
            SelectionRequested?.Invoke(index);
    }

    protected override void DrawContent(EditorRenderer renderer, Rectangle area)
        => renderer.Heading(EmoteListLayout.Left, EmoteListLayout.Width, Local("roster"));

    private sealed class EmoteListRow : EditorControl
    {
        private readonly EmoteListView listView;
        private readonly EditorControl item;
        private readonly EditorControl binding;
        private readonly EditorButton delete;

        public EmoteListRow(EmoteListView listView, int slot) : base(EmoteListLayout.Row(slot))
        {
            this.listView = listView;
            item = new(Bounds)
            {
                FocusGroup = this,
                Activate = () => listView.ActivateItem(Index, EmoteListAction.Edit),
                Paint = DrawItem
            };
            binding = new(EmoteListLayout.Binding(Bounds))
            {
                FocusGroup = this,
                Activate = () => listView.ActivateItem(Index, EmoteListAction.Rebind),
                Paint = DrawBinding
            };
            delete = new(EmoteListLayout.Delete(Bounds), "x", () => listView.ActivateItem(Index, EmoteListAction.Delete))
            {
                FocusGroup = this
            };
            Children.AddRange([item, binding, delete]);
        }

        public void Bind(int index)
        {
            Visible = index < listView.model.Entries.Count;
            Index = item.Index = binding.Index = delete.Index = index;
        }

        protected override void DrawContent(EditorRenderer renderer, Rectangle area)
        {
            bool selected = Index == listView.model.SelectedIndex;
            if (selected || item.Focused)
            {
                Rectangle shade = Bounds;
                if (renderer.UseMenuNavigation)
                    shade.Width = delete.Bounds.Right - shade.Left;
                float opacity = (selected ? 0.4f : 0f) + (!renderer.UseMenuNavigation && item.Focused ? 0.22f : 0f);
                renderer.Shade(shade, Color.Black * opacity);
                renderer.Shade(EditorLayout.Indicator(area),
                    renderer.ItemColor(selected, item.Focused || renderer.UseMenuNavigation && (binding.Focused || delete.Focused)));
            }
        }

        private void DrawBinding(EditorRenderer renderer, Rectangle area)
        {
            var entry = listView.model.Entries[Index].Binding;
            Color color = binding.Focused ? renderer.HoverColor : Color.White;
            if (entry.Key != Keys.None)
                renderer.Texture(area, Input.GuiKey(entry.Key), color);
            else if (entry.Mouse.HasValue)
                renderer.Texture(area, Input.GuiMouseButton(entry.Mouse.Value), color);
            else
                renderer.Label(area, "-", color: color);
        }

        private void DrawItem(EditorRenderer renderer, Rectangle area)
        {
            var draft = listView.model.Entries[Index].Draft;
            if (draft.IsSprite && draft.Frames.Count > 0)
                renderer.FrameThumbnail(EmoteListLayout.Thumbnail(area), draft, 0);
            else
            {
                string name = draft.IsSprite ? Local("animation") : draft.Text.Length == 0 ? Local("text") : draft.Text;
                renderer.Label(EmoteListLayout.Name(area), name, EmoteListLayout.NameScale, left: true);
            }
        }
    }
}
