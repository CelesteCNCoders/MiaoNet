using System.Globalization;
using MiaoNet.Shared;
using static Celeste.Mod.MiaoNet.PickerLayout;

namespace Celeste.Mod.MiaoNet;

internal sealed class EmoteResourcePicker
{
    private readonly EditorControl breadcrumbs = new();
    private readonly Atlas atlas;
    private readonly EmoteAtlasCategory category;
    private readonly bool useMenuNavigation;
    private readonly EditorScrollView resourceGrid = new(PickerLayout.Grid, Rows);
    private readonly EditorScrollView frameChoices = new(Choices, VisibleChoices);
    private readonly Dictionary<string, (int Cursor, int First)> scrollPositionsByPath = new();
    private readonly EditorButton parentFolderButton;
    private readonly EditorControl preview = new(Preview);
    private readonly EditorButton addButton;
    private string path = "";
    private EmoteAtlasFolder folder;
    private EmoteDraft draft = null!;
    private string? selectedResourceKey;
    private string? selectedChoiceKey;
    private float previewTime;
    private int gridIndex;
    private int choiceIndex;
    private bool isDetailsPanelActive;
    private string? attribution;

    public event Action<string>? FrameChosen;

    public EditorControl Root { get; } = new();

    public EditorControl? NavigationTarget => isDetailsPanelActive
        ? frameChoices.Children[choiceIndex - frameChoices.First]
        : resourceGrid.Count == 0 ? null : resourceGrid.Children[gridIndex - resourceGrid.First * Columns];

    public EmoteResourcePicker(EmoteAtlasCategory category, bool useMenuNavigation)
    {
        atlas = BakedEmoteData.GetAtlas(category);
        this.category = category;
        this.useMenuNavigation = useMenuNavigation;
        folder = new(atlas.Textures.Keys, path);

        parentFolderButton = new(Up, "<", () => UpOneLevel(), EditorLayout.LabelScale);
        parentFolderButton.Visible = !useMenuNavigation;
        resourceGrid.Changed += RefreshGrid;
        frameChoices.Changed += BindChoices;

        Root.Paint = (renderer, _) => renderer.Heading(Choices.Left, Choices.Width, EditorStrings.Local("preview"));
        preview.Paint = (renderer, area) =>
        {
            renderer.Texture(area, Sample(selectedChoiceKey!, draft.Fps));
            if (attribution is null)
                return;
            renderer.Label(Attribution, attribution, SourceScale, Color.LightSteelBlue);
            renderer.Label(Compatibility, EditorStrings.Local("missing_mod"), SourceScale, Color.LightGoldenrodYellow);
        };
        addButton = new(Add, EditorStrings.Local("add"), () => FrameChosen?.Invoke(selectedChoiceKey!), 1f);
        Root.Children.AddRange([parentFolderButton, breadcrumbs, preview, resourceGrid, frameChoices, addButton]);

        for (int slot = 0; slot < Rows * Columns; slot++)
            resourceGrid.Children.Add(new ResourceCell(this, slot));

        for (int i = 0; i < VisibleChoices; i++)
        {
            int slot = i;
            var button = new EditorButton(Choice(slot), "", () => ActivateChoice(slot));
            frameChoices.Children.Add(button);
        }

        RefreshBreadcrumbs();
        resourceGrid.Reset(GridRows);
    }

    private int GridRows => (folder.Folders.Count + folder.Entries.Count + Columns - 1) / Columns;

    public void Open(EmoteDraft draft)
    {
        this.draft = draft;
        RefreshChoices();
    }

    public void Update(EditorCommand command)
    {
        previewTime += Engine.RawDeltaTime;
        if (!useMenuNavigation)
            return;

        int count = folder.Folders.Count + folder.Entries.Count;
        if (!isDetailsPanelActive && count > 0)
        {
            gridIndex = EditorNavigation.Move(gridIndex, count, Rows, command, Columns);
            resourceGrid.First = EditorNavigation.Reveal(resourceGrid.First, gridIndex / Columns, Rows);
            if (gridIndex >= folder.Folders.Count)
                Select(folder.Entries[gridIndex - folder.Folders.Count]);
            else if (selectedResourceKey is not null)
            {
                selectedResourceKey = selectedChoiceKey = null;
                RefreshChoices();
            }
        }

        if (selectedResourceKey is not null && command is EditorCommand.Next or EditorCommand.Previous)
            isDetailsPanelActive = EditorNavigation.SwitchRegion(isDetailsPanelActive ? 1 : 0, 2, command) == 1;

        if (!isDetailsPanelActive)
            return;

        var frames = folder.Groups.GetValueOrDefault(selectedResourceKey!);
        int next = EditorNavigation.Move(choiceIndex, 1 + (frames?.Count ?? 0), VisibleChoices, command);
        if (next != choiceIndex)
        {
            choiceIndex = next;
            selectedChoiceKey = GetChoice(next);
            previewTime = 0;
            RefreshChoices(EditorNavigation.Reveal(frameChoices.First, choiceIndex, VisibleChoices));
        }
    }

    public bool Cancel()
    {
        if (!isDetailsPanelActive)
            return UpOneLevel();
        isDetailsPanelActive = false;
        return true;
    }

    private void Navigate(string target)
    {
        scrollPositionsByPath[path] = (gridIndex, resourceGrid.First);
        path = target;
        folder = new(atlas.Textures.Keys, path);
        selectedResourceKey = selectedChoiceKey = null;
        isDetailsPanelActive = false;
        (gridIndex, int first) = scrollPositionsByPath.GetValueOrDefault(path);
        resourceGrid.Reset(GridRows, first);
        RefreshBreadcrumbs();
        RefreshChoices();
    }

    private bool UpOneLevel()
    {
        if (path.Length == 0)
            return false;
        Navigate(path[..(path[..^1].LastIndexOf('/') + 1)]);
        return true;
    }

    private void Select(string key)
    {
        if (selectedResourceKey == key)
            return;
        selectedResourceKey = selectedChoiceKey = key;
        choiceIndex = 0;
        previewTime = 0;
        RefreshChoices(0);
    }

    private void ActivateCell(int index)
    {
        gridIndex = index;
        if (index < folder.Folders.Count)
            Navigate(folder.Folders[index]);
        else
        {
            Select(folder.Entries[index - folder.Folders.Count]);
            isDetailsPanelActive = useMenuNavigation;
        }
    }

    private void ActivateChoice(int slot)
    {
        int index = frameChoices.Children[slot].Index;
        choiceIndex = index;
        selectedChoiceKey = GetChoice(index);
        if (useMenuNavigation && draft.CanAppend(selectedChoiceKey))
        {
            isDetailsPanelActive = false;
            FrameChosen?.Invoke(selectedChoiceKey);
            return;
        }
        previewTime = 0;
        RefreshChoices();
    }

    private string GetChoice(int index)
    {
        string selectedKey = selectedResourceKey!;
        var frames = folder.Groups.GetValueOrDefault(selectedKey);
        return index == 0 ? selectedKey : frames![index - 1];
    }

    private string? SourceId(string key)
    {
        var texture = atlas[key];
        return (texture.Texture.Metadata ?? texture.Metadata)?.Source?.Mod?.Name;
    }

    private string? GetAttribution(string key)
    {
        IEnumerable<string> keys = folder.Groups.TryGetValue(key, out var frames) ? frames : [key];
        var names = keys.Select(SourceId).OfType<string>()
            .Where(id => !id.Equals(MiaoNetModule.Instance.Metadata.Name, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(id => ("modname_" + id.DialogKeyify()).DialogCleanOrNull() ?? id);
        string sources = string.Join(", ", names);
        return sources.Length == 0 ? null : PFormat.Format(CultureInfo.CurrentCulture, EditorStrings.Local("texture_from"), sources);
    }

    private MTexture Sample(string key, int fps)
    {
        if (folder.Groups.TryGetValue(key, out var frames))
            key = frames[(int)(previewTime * fps) % frames.Count];
        return atlas[key];
    }

    private void RefreshGrid()
    {
        int index = resourceGrid.First * Columns;
        foreach (ResourceCell cell in resourceGrid.Children)
            cell.Bind(index++);
    }

    private sealed class ResourceCell : EditorControl
    {
        private readonly EmoteResourcePicker picker;
        private string key = "";
        private string label = "";
        private bool directory;

        public ResourceCell(EmoteResourcePicker picker, int slot) : base(Cell(slot))
        {
            this.picker = picker;
            Activate = () => picker.ActivateCell(Index);
        }

        public void Bind(int index)
        {
            var folder = picker.folder;
            Index = index;
            Visible = index < folder.Folders.Count + folder.Entries.Count;
            if (!Visible)
                return;
            directory = index < folder.Folders.Count;
            key = directory ? folder.Folders[index] : folder.Entries[index - folder.Folders.Count];
            label = key[picker.path.Length..].TrimEnd('/');
            if (folder.Groups.TryGetValue(key, out var group))
                label += $"  ({group.Count})";
        }

        protected override void DrawContent(EditorRenderer renderer, Rectangle area)
        {
            bool selected = key == picker.selectedResourceKey;
            renderer.Shade(Bounds, Color.Black * (Focused || selected ? 0.65f : 0.28f));
            if (directory)
            {
                renderer.Shade(FolderTab(area), Color.White);
                renderer.Shade(FolderBody(area), Color.White);
                renderer.Shade(FolderLine(area), Color.Black * 0.3f);
            }
            else
                renderer.Texture(Image(area), picker.Sample(key, picker.draft.Fps));
            renderer.Label(Name(area), label, NameScale, renderer.ItemColor(selected, Focused));
        }
    }

    private void RefreshChoices(int? first = null)
    {
        attribution = selectedChoiceKey is null ? null : GetAttribution(selectedChoiceKey);
        preview.Bounds = attribution is null ? Preview : PreviewWithSource;
        int count = selectedResourceKey is null
            ? 0
            : 1 + (folder.Groups.GetValueOrDefault(selectedResourceKey)?.Count ?? 0);
        frameChoices.Reset(count, first ?? frameChoices.First);
    }

    private void BindChoices()
    {
        preview.Visible = selectedResourceKey is not null;
        frameChoices.Visible = selectedResourceKey is not null;
        addButton.Visible = !useMenuNavigation && selectedResourceKey is not null;
        addButton.Enabled = selectedChoiceKey is not null && draft.CanAppend(selectedChoiceKey);
        for (int slot = 0; slot < frameChoices.Children.Count; slot++)
        {
            var button = (EditorButton)frameChoices.Children[slot];
            int index = frameChoices.First + slot;
            button.Visible = index < frameChoices.Count;
            if (!button.Visible)
                continue;
            string item = GetChoice(index);
            string label = item[path.Length..];
            if (index == 0 && folder.Groups.TryGetValue(item, out var frames))
                label += $"  ({frames.Count})";
            button.Text = label;
            button.Index = index;
            button.Selected = selectedChoiceKey == item;
        }
    }

    private void RefreshBreadcrumbs()
    {
        parentFolderButton.Enabled = path.Length > 0;
        breadcrumbs.Children.Clear();
        int x = useMenuNavigation ? PickerLayout.Grid.Left : Breadcrumbs.Left;
        int slot = (Breadcrumbs.Right - x) / (path.Count(c => c == '/') + 1);
        int separator = Math.Min(SeparatorWidth, slot / 4);
        for (int start = -1; start < path.Length;)
        {
            int end = start < 0 ? 0 : path.IndexOf('/', start) + 1;
            string label = start < 0 ? category.ToString() : path[start..(end - 1)];
            var size = MiaoNetFont.Measure(label);
            float scale = Math.Min(EditorLayout.LabelScale, (slot - separator) / size.X);
            int width = (int)Math.Ceiling(size.X * scale);
            int height = (int)Math.Ceiling(size.Y * scale);
            var segment = new EditorControl(new(x, Breadcrumbs.Center.Y - height / 2, width, height));
            segment.Paint = (renderer, area) => MiaoNetFont.DrawOutline(label, renderer.At(area.Left, area.Center.Y),
                new Vector2(0f, 0.5f), Vector2.One * scale, segment.Focused ? renderer.HoverColor : Color.White);
            breadcrumbs.Children.Add(segment);
            x += width;
            if (end < path.Length)
            {
                segment.Activate = () => Navigate(path[..end]);
                breadcrumbs.Children.Add(new EditorControl(new(x, Breadcrumbs.Top, separator, Breadcrumbs.Height))
                {
                    Paint = (renderer, area) => renderer.Label(area, "/", color: Color.Gray)
                });
            }
            x += separator;
            start = end;
        }
    }
}
