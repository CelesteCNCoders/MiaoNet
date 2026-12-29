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
    private readonly Action<string> append;
    private readonly EditorScroll grid = new(PickerLayout.Grid, Rows);
    private readonly EditorScroll choices = new(Choices, VisibleChoices);
    private readonly Dictionary<string, (int Cursor, int First)> locations = new();
    private readonly EditorButton up;
    private readonly EditorControl preview = new(Preview);
    private readonly EditorButton add;
    private string path = "";
    private EmoteAtlasFolder folder;
    private EmoteEditorDraft draft = null!;
    private string? selected;
    private string? choice;
    private float time;
    private int cursor;
    private int choiceIndex;
    private bool details;
    private string? attribution;

    public EditorControl Root { get; } = new();

    public EditorControl? NavigationTarget => details ? choices.Children[choiceIndex - choices.First]
        : grid.Count == 0 ? null : grid.Children[cursor - grid.First * Columns];

    public EmoteResourcePicker(EmoteAtlasCategory category, bool useMenuNavigation, Action<string> append)
    {
        atlas = BakedEmoteData.GetAtlas(category);
        this.category = category;
        this.useMenuNavigation = useMenuNavigation;
        this.append = append;
        folder = new(atlas.Textures.Keys, path);

        up = new(Up, "<", () => UpOneLevel(), EditorLayout.LabelScale);
        up.Visible = !useMenuNavigation;
        grid.Changed = RefreshGrid;
        choices.Changed = BindChoices;

        Root.Paint = (ui, _) => ui.Heading(Choices.Left, Choices.Width, EditorUI.Local("preview"));
        preview.Paint = (ui, area) =>
        {
            ui.Texture(area, Sample(choice!, draft.Fps));
            if (attribution is null)
                return;
            ui.Label(Attribution, attribution, SourceScale, Color.LightSteelBlue);
            ui.Label(Compatibility, EditorUI.Local("missing_mod"), SourceScale, Color.LightGoldenrodYellow);
        };
        add = new(Add, EditorUI.Local("add"), () => append(choice!), 1f);
        Root.Children.AddRange([up, breadcrumbs, preview, grid, choices, add]);

        for (int slot = 0; slot < Rows * Columns; slot++)
            grid.Children.Add(new ResourceCell(this, slot));

        for (int i = 0; i < VisibleChoices; i++)
        {
            int slot = i;
            var button = new EditorButton(Choice(slot), "", () => ActivateChoice(slot));
            choices.Children.Add(button);
        }

        RefreshBreadcrumbs();
        grid.Reset(GridRows);
    }

    private int GridRows => (folder.Folders.Count + folder.Entries.Count + Columns - 1) / Columns;

    public void Open(EmoteEditorDraft draft)
    {
        this.draft = draft;
        RefreshChoices();
    }

    public void Update(EditorCommand command)
    {
        time += Engine.RawDeltaTime;
        if (!useMenuNavigation)
            return;

        int count = folder.Folders.Count + folder.Entries.Count;
        if (!details && count > 0)
        {
            cursor = EditorNavigation.Move(cursor, count, Rows, command, Columns);
            grid.First = EditorNavigation.Reveal(grid.First, cursor / Columns, Rows);
            if (cursor >= folder.Folders.Count)
                Select(folder.Entries[cursor - folder.Folders.Count]);
            else if (selected is not null)
            {
                selected = choice = null;
                RefreshChoices();
            }
        }

        if (selected is not null && command is EditorCommand.Next or EditorCommand.Previous)
            details = EditorNavigation.SwitchRegion(details ? 1 : 0, 2, command) == 1;

        if (!details)
            return;

        var frames = folder.Groups.GetValueOrDefault(selected!);
        int next = EditorNavigation.Move(choiceIndex, 1 + (frames?.Count ?? 0), VisibleChoices, command);
        if (next != choiceIndex)
        {
            choiceIndex = next;
            choice = GetChoice(next);
            time = 0;
            RefreshChoices(EditorNavigation.Reveal(choices.First, choiceIndex, VisibleChoices));
        }
    }

    public bool Cancel()
    {
        if (!details)
            return UpOneLevel();
        details = false;
        return true;
    }

    private void Navigate(string target)
    {
        locations[path] = (cursor, grid.First);
        path = target;
        folder = new(atlas.Textures.Keys, path);
        selected = choice = null;
        details = false;
        (cursor, int first) = locations.GetValueOrDefault(path);
        grid.Reset(GridRows, first);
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
        if (selected == key)
            return;
        selected = choice = key;
        choiceIndex = 0;
        time = 0;
        RefreshChoices(0);
    }

    private void ActivateCell(int index)
    {
        cursor = index;
        if (index < folder.Folders.Count)
            Navigate(folder.Folders[index]);
        else
        {
            Select(folder.Entries[index - folder.Folders.Count]);
            details = useMenuNavigation;
        }
    }

    private void ActivateChoice(int slot)
    {
        int index = choices.Children[slot].Index;
        choiceIndex = index;
        choice = GetChoice(index);
        if (useMenuNavigation && draft.CanAppend(choice))
        {
            details = false;
            append(choice);
            return;
        }
        time = 0;
        RefreshChoices();
    }

    private string GetChoice(int index)
    {
        string selectedKey = selected!;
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
        return sources.Length == 0 ? null : PFormat.Format(CultureInfo.CurrentCulture, EditorUI.Local("texture_from"), sources);
    }

    private MTexture Sample(string key, int fps)
    {
        if (folder.Groups.TryGetValue(key, out var frames))
            key = frames[(int)(time * fps) % frames.Count];
        return atlas[key];
    }

    private void RefreshGrid()
    {
        int index = grid.First * Columns;
        foreach (ResourceCell cell in grid.Children)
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

        protected override void DrawContent(EditorUI ui, Rectangle area)
        {
            bool selected = key == picker.selected;
            ui.Shade(Bounds, Color.Black * (Focused || selected ? 0.65f : 0.28f));
            if (directory)
            {
                ui.Shade(FolderTab(area), Color.White);
                ui.Shade(FolderBody(area), Color.White);
                ui.Shade(FolderLine(area), Color.Black * 0.3f);
            }
            else
                ui.Texture(Image(area), picker.Sample(key, picker.draft.Fps));
            ui.Label(Name(area), label, NameScale, ui.ItemColor(selected, Focused));
        }
    }

    private void RefreshChoices(int? first = null)
    {
        attribution = choice is null ? null : GetAttribution(choice);
        preview.Bounds = attribution is null ? Preview : PreviewWithSource;
        int count = selected is null ? 0 : 1 + (folder.Groups.GetValueOrDefault(selected)?.Count ?? 0);
        choices.Reset(count, first ?? choices.First);
    }

    private void BindChoices()
    {
        preview.Visible = selected is not null;
        choices.Visible = selected is not null;
        add.Visible = !useMenuNavigation && selected is not null;
        add.Enabled = choice is not null && draft.CanAppend(choice);
        for (int slot = 0; slot < choices.Children.Count; slot++)
        {
            var button = (EditorButton)choices.Children[slot];
            int index = choices.First + slot;
            button.Visible = index < choices.Count;
            if (!button.Visible)
                continue;
            string item = GetChoice(index);
            string label = item[path.Length..];
            if (index == 0 && folder.Groups.TryGetValue(item, out var frames))
                label += $"  ({frames.Count})";
            button.Text = label;
            button.Index = index;
            button.Selected = choice == item;
        }
    }

    private void RefreshBreadcrumbs()
    {
        up.Enabled = path.Length > 0;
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
            segment.Paint = (ui, area) => MiaoNetFont.DrawOutline(label, ui.At(area.Left, area.Center.Y),
                new Vector2(0f, 0.5f), Vector2.One * scale, segment.Focused ? ui.HoverColor : Color.White);
            breadcrumbs.Children.Add(segment);
            x += width;
            if (end < path.Length)
            {
                segment.Activate = () => Navigate(path[..end]);
                breadcrumbs.Children.Add(new EditorControl(new(x, Breadcrumbs.Top, separator, Breadcrumbs.Height))
                {
                    Paint = (ui, area) => ui.Label(area, "/", color: Color.Gray)
                });
            }
            x += separator;
            start = end;
        }
    }
}
