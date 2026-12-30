using System.Globalization;
using MiaoNet.Shared;
using static Celeste.Mod.MiaoNet.EditorStrings;

namespace Celeste.Mod.MiaoNet;

internal sealed class MiaoNetEmoteEditorMenu : TextMenu
{
    private readonly EmoteEditorModel model;
    private readonly EditorInput input;
    private readonly EditorFocusManager focus;
    private readonly EditorRenderer renderer;
    private readonly EditorControl editorRoot = new();
    private readonly EditorHints hints;
    private readonly EmoteListView emoteListView;
    private readonly EditorTextField textField;
    private readonly EmoteAnimationPanel animationPanel;
    private readonly EmotePreviewPanel previewPanel;
    private readonly Dictionary<EmoteAtlasCategory, EmoteResourcePicker> pickersByCategory = [];
    private readonly Action onBack;
    private EmoteResourcePicker? activePicker;
    private float pickerSlideProgress;
    private float backdropAlpha;
    private EditorConfirmationDialog? confirmationDialog;
    private bool mouseWasVisible;
    private bool inputUIWasVisible;
    private bool isReadyForInput;
    private bool isEditPanelActive;
    private EditorHotkeyCaptureOverlay? hotkeyCaptureOverlay;

    public MiaoNetEmoteEditorMenu(Action onBack)
    {
        this.onBack = onBack;
        model = new(MiaoNetModule.Settings.EmoteEntries);
        input = new(MiaoNetModule.Settings.UseMouseInEmoteEditor);
        focus = new(this, input.UseMenuNavigation);
        renderer = new(focus);
        hints = new(this);
        Focused = AutoScroll = false;
        MinWidth = FrameLayout.OptionWidth;

        textField = new();
        emoteListView = new(model);
        previewPanel = new(input.UseMenuNavigation);
        animationPanel = new(this, input.UseMenuNavigation);

        emoteListView.SelectionRequested += OnSelectionRequested;
        emoteListView.ItemActivated += OnItemActivated;
        emoteListView.AddRequested += OnAddRequested;
        textField.TextChanged += OnDraftChanged;
        animationPanel.AnimationChanged += OnDraftChanged;
        animationPanel.ResourcePickerRequested += OnResourcePickerRequested;
        animationPanel.CategoryChangeRequested += OnCategoryChangeRequested;

        editorRoot.Children.AddRange([emoteListView, animationPanel, textField, previewPanel]);
        AddBackButton(editorRoot);
        BindCurrentDraft();
    }

    private void AddBackButton(EditorControl root)
    {
        if (!input.UseMenuNavigation)
            root.Children.Add(new EditorButton(EditorLayout.Back, "< " + Local("back"), Back, EditorLayout.BackScale) { Left = true });
    }

    public override void Added(Scene scene)
    {
        base.Added(scene);
        mouseWasVisible = Engine.Instance.IsMouseVisible;
        Engine.Instance.IsMouseVisible = !input.UseMenuNavigation;
        if (scene is Overworld overworld)
        {
            inputUIWasVisible = overworld.ShowInputUI;
            overworld.ShowInputUI = false;
        }
    }

    private void ReleaseInput()
    {
        textField.Blur();
        Engine.Instance.IsMouseVisible = mouseWasVisible;
        if (Scene is Overworld overworld)
            overworld.ShowInputUI = inputUIWasVisible;
    }

    public override void Removed(Scene scene)
    {
        ReleaseInput();
        base.Removed(scene);
    }

    public override void SceneEnd(Scene scene)
    {
        ReleaseInput();
        base.SceneEnd(scene);
    }

    private void BindCurrentDraft()
    {
        var draft = model.CurrentDraft;
        textField.Bind(draft);
        animationPanel.Bind(draft);
        previewPanel.Bind(draft);
    }

    private void OnDraftChanged()
    {
        model.MarkDirty();
        previewPanel.Play();
    }

    private void OnSelectionRequested(int index)
    {
        if (!model.Select(index))
            return;
        BindCurrentDraft();
        previewPanel.Play();
    }

    private void OnItemActivated(int index, EmoteListAction action)
    {
        model.Select(index);
        BindCurrentDraft();
        switch (action)
        {
            case EmoteListAction.Edit:
                EnterDraft();
                break;
            case EmoteListAction.ChangeHotkey:
                hotkeyCaptureOverlay = new(model.CurrentEntry!.Hotkey);
                hotkeyCaptureOverlay.HotkeyChanged += model.MarkDirty;
                break;
            case EmoteListAction.Delete:
                ShowConfirmation("delete", OnDeleteConfirmed);
                break;
        }
    }

    private void OnAddRequested(bool sprite)
    {
        model.Add(sprite);
        emoteListView.RefreshEntries();
        BindCurrentDraft();
        EnterDraft();
    }

    private void OnDeleteConfirmed()
    {
        model.DeleteCurrent();
        emoteListView.RefreshEntries();
        BindCurrentDraft();
    }

    private void EnterDraft()
    {
        SetEditPanelActive(input.UseMenuNavigation);
        previewPanel.Play();
    }

    private void ShowConfirmation(string action, Action accept)
        => confirmationDialog = new(Local(action + "_title"), CloseConfirmation, Local("cancel"), (Local(action), accept));

    private void CloseConfirmation() => confirmationDialog = null;

    private void SetEditPanelActive(bool active)
    {
        isEditPanelActive = active;
        if (active && textField.Visible)
            textField.Focus();
        else
            textField.Blur();
    }

    private EditorControl ActiveRoot => confirmationDialog ?? activePicker?.Root ?? editorRoot;

    private EditorControl? NavigationTarget
    {
        get
        {
            if (!input.UseMenuNavigation)
                return null;
            if (confirmationDialog is not null)
                return confirmationDialog.NavigationTarget;
            if (activePicker is not null)
                return activePicker.NavigationTarget;
            if (!isEditPanelActive)
                return emoteListView.NavigationTarget;
            return animationPanel.Visible ? animationPanel.NavigationTarget : null;
        }
    }

    public override void Update()
    {
        base.Update();
        if (!isReadyForInput || !Engine.Instance.IsActive)
            return;
        if (hotkeyCaptureOverlay is not null)
        {
            if (hotkeyCaptureOverlay.Update())
                hotkeyCaptureOverlay = null;
            return;
        }
        EditorCommand command = input.Read(textField.Editing);
        if (input.UseMenuNavigation)
            hints.Press(command, textField.Editing, Scene.RawTimeActive);
        if (textField.Editing)
            textField.Update();
        if (command == EditorCommand.Cancel)
            Cancel();
        else
        {
            if (confirmationDialog is not null)
                confirmationDialog.Update(command);
            else if (activePicker is not null)
                activePicker.Update(command);
            else
                UpdateEditor(command);
            input.Dispatch(ActiveRoot, NavigationTarget, command);
        }
        var target = isReadyForInput && hotkeyCaptureOverlay is null
            ? input.ResolveTarget(ActiveRoot, NavigationTarget)
            : null;
        focus.SetFocus(target);
    }

    private void UpdateEditor(EditorCommand command)
    {
        if (!input.UseMenuNavigation)
        {
            if (command == EditorCommand.Confirm)
                textField.Blur();
        }
        else if (command is EditorCommand.Next or EditorCommand.Previous && model.CurrentDraft is not null)
            SetEditPanelActive(EditorNavigation.SwitchRegion(isEditPanelActive ? 1 : 0, 2, command) == 1);
        else if (command == EditorCommand.Play)
            previewPanel.Play();
        else if (isEditPanelActive)
        {
            if (animationPanel.Visible)
                animationPanel.Navigate(command);
        }
        else
            emoteListView.Navigate(command);

        if (previewPanel.Visible)
            previewPanel.Update();
    }

    private void Cancel()
    {
        if (confirmationDialog is not null)
            confirmationDialog = null;
        else if (activePicker is not null)
        {
            if (!activePicker.Cancel())
                Back();
        }
        else if (textField.Editing || isEditPanelActive)
            SetEditPanelActive(false);
        else
            Back();
    }

    private void OnCategoryChangeRequested(EmoteAtlasCategory category)
    {
        void Apply() => animationPanel.ChangeCategory(category);

        if (model.CurrentDraft!.Frames.Count == 0)
            Apply();
        else
            ShowConfirmation("switch", Apply);
    }

    private void OnResourcePickerRequested()
    {
        var draft = model.CurrentDraft!;
        if (!pickersByCategory.TryGetValue(draft.Category, out activePicker))
        {
            activePicker = new(draft.Category, input.UseMenuNavigation);
            activePicker.FrameChosen += OnFrameChosen;
            AddBackButton(activePicker.Root);
            pickersByCategory.Add(draft.Category, activePicker);
        }
        activePicker.Open(draft);
        SlidePicker(true);
    }

    private void OnFrameChosen(string key)
    {
        animationPanel.AppendFrame(key);
        SlidePicker(false);
    }

    private void Back()
    {
        if (activePicker is not null)
        {
            SlidePicker(false);
            Audio.Play(SFX.ui_main_button_back);
            return;
        }
        if (!model.IsDirty)
        {
            ExitEditor();
            return;
        }

        var result = model.PrepareSave();
        if (result.InvalidIndex is int invalidIndex)
        {
            confirmationDialog = new(PFormat.Format(CultureInfo.CurrentCulture, Local("invalid"), invalidIndex + 1),
                CloseConfirmation, Local("continue"), (Local("discard"), ExitEditor));
            return;
        }
        string title = result.EmptyCount == 0 ? Local("save_title")
            : PFormat.Format(CultureInfo.CurrentCulture, Local("empty_title"), result.EmptyCount);
        confirmationDialog = new(title, CloseConfirmation, Local("continue"),
            (Local(result.EmptyCount == 0 ? "save" : "remove_empty"), () =>
            {
                MiaoNetModule.Instance.SaveEmotes(result.Entries);
                ExitEditor();
            }),
            (Local("discard"), ExitEditor));
    }

    private void ExitEditor()
    {
        isReadyForInput = false;
        textField.Blur();
        FlyOut();
        onBack();
    }

    private void SlidePicker(bool opening)
    {
        isReadyForInput = false;
        Tween.Set(this, Tween.TweenMode.Oneshot, 0.25f, Ease.QuadInOut, t =>
        {
            pickerSlideProgress = opening ? t.Eased : 1f - t.Eased;
        }).OnComplete = _ =>
        {
            if (!opening)
                activePicker = null;
            isReadyForInput = true;
        };
    }

    public override void Render()
    {
        HiresRenderer.EndRender();
        HiresRenderer.BeginRender(sampler: MiaoNetGraphics.HudSampler);
        try
        {
            RenderEditor();
        }
        finally
        {
            HiresRenderer.EndRender();
            HiresRenderer.BeginRender();
        }
    }

    private void RenderEditor()
    {
        Draw.Rect(-1f, -1f, Engine.Width + 2, Engine.Height + 2, Color.Black * (0.78f * backdropAlpha));
        renderer.HoverColor = HighlightColor;
        renderer.Offset = X - EditorLayout.CenterX - Engine.Width * pickerSlideProgress;
        if (pickerSlideProgress < 1f)
        {
            DrawTitle(Dialog.Clean("miaonet_options_emote_editor"));
            renderer.Panel(EditorLayout.EmoteListPanel);
            renderer.Panel(EditorLayout.EditPanel);
            renderer.Panel(EditorLayout.PreviewPanel);
            renderer.Heading(EditorLayout.EditLeft, EditorLayout.EditWidth, Local("edit"));
            renderer.Heading(PreviewLayout.Left, PreviewLayout.Width, Local("preview"));
            editorRoot.Render(renderer);
        }
        if (pickerSlideProgress > 0f)
        {
            renderer.Offset += Engine.Width;
            DrawTitle(Local("pick"));
            renderer.Panel(PickerLayout.BrowserPanel);
            renderer.Panel(PickerLayout.DetailsPanel);
            activePicker!.Root.Render(renderer);
        }
        confirmationDialog?.Render(renderer);
        hotkeyCaptureOverlay?.Render(renderer);
        if (!input.UseMenuNavigation || !isReadyForInput || hotkeyCaptureOverlay is not null)
            return;
        if (confirmationDialog is not null || model.CurrentDraft is null)
            hints.RenderBasic();
        else if (textField.Editing)
            hints.RenderText();
        else if (activePicker is not null)
            hints.RenderPicker();
        else
            hints.RenderEditor();
    }

    private void DrawTitle(string title)
        => ActiveFont.DrawEdgeOutline(title, renderer.At(EditorLayout.CenterX, EditorLayout.TitleY),
            new Vector2(0.5f), Vector2.One * EditorLayout.TitleScale, Color.Gray, 4f, Color.DarkSlateBlue, 2f, Color.Black);

    public void FlyIn()
    {
        Focused = false;
        float targetX = X;
        float fromX = targetX + Engine.Width;
        X = fromX;
        Tween.Set(this, Tween.TweenMode.Oneshot, 0.25f, Ease.QuadInOut, t =>
        {
            backdropAlpha = t.Eased;
            X = MathHelper.Lerp(fromX, targetX, t.Eased);
        }).OnComplete = _ => isReadyForInput = true;
    }

    private void FlyOut()
    {
        float fromX = X;
        float toX = fromX + Engine.Width;
        Tween.Set(this, Tween.TweenMode.Oneshot, 0.25f, Ease.QuadInOut, t =>
        {
            backdropAlpha = 1f - t.Eased;
            X = MathHelper.Lerp(fromX, toX, t.Eased);
        }).OnComplete = _ => Close();
    }
}
