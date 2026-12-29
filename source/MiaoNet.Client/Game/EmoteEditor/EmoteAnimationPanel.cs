using MiaoNet.Shared;
using static Celeste.Mod.MiaoNet.EditorUI;

namespace Celeste.Mod.MiaoNet;

internal sealed class EmoteAnimationPanel : EditorControl
{
    private const int MaxFps = 60;
    private const int AddRow = 3;
    private const int FirstFrame = AddRow + 1;
    private static readonly EmoteAtlasCategory[] Categories = Enum.GetValues<EmoteAtlasCategory>();
    private readonly Dictionary<(EmoteAtlasCategory, string), List<string>> splitGroups = [];
    private readonly EditorControl categoryButtons = new();
    private readonly TextMenu.Slider fpsSlider = new(Local("frame_rate"), FormatFps, 0, MaxFps);
    private readonly TextMenu.OnOff loopToggle = new(Local("loop"), true);
    private readonly EditorOption fpsOption;
    private readonly EditorOption loopOption;
    private readonly EditorButton addFrameButton;
    private readonly EditorScroll frameList = new(FrameLayout.ListArea, FrameLayout.VisibleRows);
    private EmoteEditorDraft? boundDraft;
    private EmoteEditorDraft Draft => boundDraft ?? throw new InvalidOperationException("No animation is bound.");
    private int rowIndex;
    private int actionIndex;
    private int categoryIndex;

    public event Action? AnimationChanged;
    public event Action? ResourcePickerRequested;
    public event Action<EmoteAtlasCategory>? CategoryChangeRequested;

    private static string FormatFps(int value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public EmoteAnimationPanel(TextMenu menu, bool useMenuNavigation)
    {
        menu.Add(fpsSlider);
        menu.Add(loopToggle);
        fpsSlider.Change(value =>
        {
            Draft.Fps = value;
            AnimationChanged?.Invoke();
        });
        loopToggle.Change(value =>
        {
            Draft.Loop = value;
            AnimationChanged?.Invoke();
        });
        for (int i = 0; i < Categories.Length; i++)
        {
            int slot = i;
            categoryButtons.Children.Add(new EditorButton(FrameLayout.Category(i), Categories[i].ToString(),
                () => RequestCategoryChange(slot), FrameLayout.CategoryScale) { FocusGroup = categoryButtons });
        }
        fpsOption = new(fpsSlider, FrameLayout.Option(FrameLayout.FpsY, (int)menu.Width), useMenuNavigation);
        loopOption = new(loopToggle, FrameLayout.Option(FrameLayout.LoopY, (int)menu.Width), useMenuNavigation);
        addFrameButton = new(FrameLayout.AddFrame, "+", () => ResourcePickerRequested?.Invoke(), FrameLayout.AddScale)
        {
            Framed = true
        };
        Children.AddRange([categoryButtons, fpsOption, loopOption, addFrameButton, frameList]);
        for (int slot = 0; slot < FrameLayout.VisibleRows; slot++)
            frameList.Children.Add(new FrameRow(this, slot));
        frameList.Changed = BindRows;
    }

    public void Bind(EmoteEditorDraft? value)
    {
        boundDraft = value is { IsSprite: true } ? value : null;
        Visible = boundDraft is not null;
        if (boundDraft is null)
            return;

        var draft = boundDraft;
        categoryIndex = Array.IndexOf(Categories, draft.Category);
        for (int i = 0; i < categoryButtons.Children.Count; i++)
            ((EditorButton)categoryButtons.Children[i]).Selected = i == categoryIndex;
        if (fpsSlider.Values.Count > MaxFps + 1)
            fpsSlider.Values.RemoveAt(MaxFps + 1);
        if (draft.Fps > MaxFps)
            fpsSlider.Add(FormatFps(draft.Fps), draft.Fps, true);
        else
            fpsSlider.Index = draft.Fps;
        loopToggle.Index = draft.Loop ? 1 : 0;
        rowIndex = actionIndex = 0;
        Refresh(0);
    }

    private void RequestCategoryChange(int slot)
    {
        if (slot != categoryIndex)
            CategoryChangeRequested?.Invoke(Categories[slot]);
    }

    public void ChangeCategory(EmoteAtlasCategory category)
    {
        Draft.Category = category;
        Draft.Frames.Clear();
        Bind(Draft);
        AnimationChanged?.Invoke();
    }

    public void Append(string key)
    {
        Draft.Frames.Add(key);
        rowIndex = AddRow;
        actionIndex = 0;
        Refresh(Draft.Frames.Count - FrameLayout.VisibleRows);
        AnimationChanged?.Invoke();
    }

    private void Refresh(int first)
    {
        frameList.Reset(Draft.Frames.Count, first);
        addFrameButton.Enabled = frameList.Count < byte.MaxValue;
        rowIndex = Math.Min(rowIndex, FirstFrame + frameList.Count - 1);
        if (rowIndex == AddRow && !addFrameButton.Enabled)
            rowIndex = FirstFrame + frameList.Count - 1;
    }

    private void BindRows()
    {
        int index = frameList.First;
        foreach (FrameRow child in frameList.Children)
            child.Bind(index++);
    }

    private FrameRow CurrentRow => (FrameRow)frameList.Children[rowIndex - FirstFrame - frameList.First];

    public EditorControl NavigationTarget => rowIndex switch
    {
        0 => categoryButtons.Children[categoryIndex],
        1 => fpsOption,
        2 => loopOption,
        AddRow => addFrameButton,
        _ => CurrentRow.Actions[Math.Min(actionIndex, CurrentRow.Actions.Count - 1)]
    };

    public void Navigate(EditorCommand command)
    {
        int previous = rowIndex;
        rowIndex = EditorNavigation.Move(rowIndex, FirstFrame + frameList.Count, FrameLayout.VisibleRows, command);
        if (rowIndex == AddRow && !addFrameButton.Enabled)
            rowIndex += previous > AddRow ? -1 : 1;
        int direction = command == EditorCommand.Left ? -1 : command == EditorCommand.Right ? 1 : 0;
        if (rowIndex >= FirstFrame)
        {
            frameList.First = EditorNavigation.Reveal(frameList.First, rowIndex - FirstFrame, FrameLayout.VisibleRows);
            actionIndex = Math.Clamp(actionIndex + direction, 0, CurrentRow.Actions.Count - 1);
        }
        else if (rowIndex == 0 && direction != 0)
            RequestCategoryChange(Math.Clamp(categoryIndex + direction, 0, Categories.Length - 1));
        else if (NavigationTarget is EditorOption option)
            option.Adjust(direction);
    }

    private void Changed(int index)
    {
        rowIndex = FirstFrame + index;
        Refresh(EditorNavigation.Reveal(frameList.First, index, FrameLayout.VisibleRows));
        AnimationChanged?.Invoke();
    }

    private List<string> SplitGroup(EmoteEditorDraft draft, int index)
    {
        string key = draft.Frames[index];
        if (!splitGroups.TryGetValue((draft.Category, key), out var group))
        {
            Atlas atlas = BakedEmoteData.GetAtlas(draft.Category);
            group = EmoteAtlasFolder.ResolveFrames(key, atlas.Textures.ContainsKey);
            // A key that itself expands cannot represent a standalone frame.
            if (group.Count > 1 && group.Exists(frame => atlas.HasAtlasSubtexturesAt(frame, 1)))
                group.Clear();
            splitGroups.Add((draft.Category, key), group);
        }
        return group;
    }

    private sealed class FrameRow : EditorControl
    {
        private readonly EmoteAnimationPanel editor;
        private readonly EditorButton split;
        private readonly EditorButton up;
        private readonly EditorButton down;
        public List<EditorControl> Actions { get; } = [];

        public FrameRow(EmoteAnimationPanel editor, int slot)
        {
            this.editor = editor;
            Bounds = FrameLayout.Row(slot);
            int y = Bounds.Y;
            split = new(FrameLayout.Split(y), Local("split"), Split, FrameLayout.CountScale) { FocusGroup = this };
            up = new(FrameLayout.Up(y), "↑", () => Move(-1)) { FocusGroup = this };
            down = new(FrameLayout.Down(y), "↓", () => Move(1)) { FocusGroup = this };
            var delete = new EditorButton(FrameLayout.Delete(y), "x", Delete) { FocusGroup = this };
            Children.AddRange([split, up, down, delete]);
        }

        public void Bind(int index)
        {
            var draft = editor.Draft;
            Index = index;
            Visible = index < draft.Frames.Count;
            if (!Visible)
                return;
            var group = editor.SplitGroup(draft, index);
            split.Visible = group.Count > 1;
            split.Enabled = draft.CanSplit(index, group);
            up.Enabled = index > 0;
            down.Enabled = index + 1 < draft.Frames.Count;
            Actions.Clear();
            foreach (var child in Children)
            {
                child.Index = index;
                if (child.Visible && child.Enabled)
                    Actions.Add(child);
            }
        }

        private void Split()
        {
            var draft = editor.Draft;
            draft.Split(Index, editor.SplitGroup(draft, Index));
            editor.Changed(Index);
        }

        private void Move(int delta)
        {
            var entries = editor.Draft.Frames;
            int next = Index + delta;
            (entries[Index], entries[next]) = (entries[next], entries[Index]);
            editor.Changed(next);
        }

        private void Delete()
        {
            editor.Draft.Frames.RemoveAt(Index);
            editor.Changed(Index);
        }

        protected override void DrawContent(EditorUI ui, Rectangle area)
        {
            int count = ui.FrameThumbnail(FrameLayout.Thumbnail(area.Y), editor.Draft, Index);
            if (count > 1)
                ui.Label(FrameLayout.Count(area.Y),
                    $"({count} {Local("frames")})", FrameLayout.CountScale, Color.LightGray, left: true);
        }
    }
}
