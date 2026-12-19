using System.Globalization;
using MiaoNet.Shared;
using static Celeste.Mod.MiaoNet.EditorUI;

namespace Celeste.Mod.MiaoNet;

internal sealed class MiaoNetEmoteEditorMenu : TextMenu
{
    private readonly EditorUI ui;
    private readonly EditorControl page = new();
    private readonly EditorHints hints;
    private readonly EmoteRoster roster;
    private readonly EditorTextField field;
    private readonly EmoteAnimationEditor animation;
    private readonly EmotePreview preview;
    private readonly Dictionary<EmoteAtlasCategory, EmoteResourcePicker> browsers = [];
    private readonly Action onBack;
    private EmoteResourcePicker? picker;
    private float pickerProgress;
    private float backdropAlpha;
    private EditorConfirmation? confirmation;
    private bool mouseWasVisible;
    private bool inputUIWasVisible;
    private bool ready;
    private bool editing;
    private bool isDirty;
    private EditorBindingCapture? capture;

    public MiaoNetEmoteEditorMenu(Action onBack)
    {
        this.onBack = onBack;
        ui = new EditorUI(this, MiaoNetModule.Settings.UseMouseInEmoteEditor);
        hints = new(this);
        Focused = AutoScroll = false;
        MinWidth = FrameLayout.OptionWidth;
        field = new(MarkDirty);
        roster = new(MiaoNetModule.Settings, EnterDraft, RequestBinding, RequestDelete, MarkDirty);
        preview = new(ui.Keyboard);
        animation = new(this, ui.Keyboard, OpenPicker, accept => Confirm("switch", accept), draft =>
        {
            MarkDirty();
            preview.Play(draft);
        });
        page.Children.AddRange([roster, animation, field, preview]);
        AddBackButton(page);
        SelectDraft();
    }

    private void AddBackButton(EditorControl root)
    {
        if (!ui.Keyboard)
            root.Children.Add(new EditorButton(EditorLayout.Back, "< " + Local("back"), Back, EditorLayout.BackScale) { Left = true });
    }

    public override void Added(Scene scene)
    {
        base.Added(scene);
        mouseWasVisible = Engine.Instance.IsMouseVisible;
        Engine.Instance.IsMouseVisible = !ui.Keyboard;
        if (scene is Overworld overworld)
        {
            inputUIWasVisible = overworld.ShowInputUI;
            overworld.ShowInputUI = false;
        }
    }

    private void ReleaseInput()
    {
        field.Blur();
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

    private void SelectDraft()
    {
        SetEditing(false);
        var draft = roster.Current;
        preview.Visible = draft is not null;
        field.Draft = draft;
        field.Visible = draft?.IsSprite == false;
        animation.Visible = draft?.IsSprite == true;
        if (draft is null)
            return;
        if (draft.IsSprite)
            animation.Bind(draft);
        preview.Stop(draft);
    }

    private void EnterDraft()
    {
        SelectDraft();
        SetEditing(ui.Keyboard);
        preview.Play(roster.Current!);
    }

    private void MarkDirty() => isDirty = true;

    private void RequestBinding()
    {
        SelectDraft();
        capture = new(roster.CurrentEntry, MarkDirty);
    }

    private void RequestDelete()
    {
        SelectDraft();
        Confirm("delete", () =>
        {
            roster.Delete();
            SelectDraft();
        });
    }

    private void Confirm(string action, Action accept)
        => confirmation = new(Local(action + "_title"), CloseDialog, Local("cancel"), (Local(action), accept));

    private void CloseDialog() => confirmation = null;

    private void SetEditing(bool active)
    {
        editing = active;
        if (active && field.Visible)
            field.Focus();
        else
            field.Blur();
    }

    private EditorControl ActiveRoot => confirmation ?? picker?.Root ?? page;

    private EditorControl? Target
    {
        get
        {
            if (!ui.Keyboard)
                return null;
            if (confirmation is not null)
                return confirmation.Target;
            if (picker is not null)
                return picker.Focused;
            if (!editing)
                return roster.Target;
            return animation.Visible ? animation.Target : null;
        }
    }

    public override void Update()
    {
        base.Update();
        if (!ready || !Engine.Instance.IsActive)
            return;
        if (capture is not null)
        {
            if (capture.Update())
            {
                capture = null;
                Input.ESC.ConsumePress();
                Input.MenuCancel.ConsumePress();
                Input.MenuConfirm.ConsumePress();
            }
            return;
        }
        EditorCommand command = ui.Keyboard ? EditorInput.Read(field.Editing)
            : MInput.Mouse.PressedRightButton ? EditorCommand.Cancel : EditorCommand.None;
        if (ui.Keyboard)
            hints.Press(command, field.Editing, Scene.RawTimeActive);
        if (field.Editing)
            field.Update();
        if (command == EditorCommand.Cancel)
            Cancel();
        else
        {
            if (confirmation is not null)
                confirmation.Update(command);
            else if (picker is not null)
                picker.Update(command);
            else
                UpdateEditor(command);
            ui.Dispatch(ActiveRoot, Target, command);
        }
        ui.Focus(!ready || capture is not null ? null : ui.Keyboard ? Target : ActiveRoot.HitTest(EditorUI.MousePoint()));
    }

    private void UpdateEditor(EditorCommand command)
    {
        if (!ui.Keyboard)
        {
            if (MInput.Mouse.PressedLeftButton)
                field.Blur();
        }
        else if (command is EditorCommand.Next or EditorCommand.Previous && roster.Current is not null)
            SetEditing(EditorNavigation.SwitchRegion(editing ? 1 : 0, 2, command) == 1);
        else if (command == EditorCommand.Play && roster.Current is not null)
            preview.Play(roster.Current);
        else if (editing)
        {
            if (animation.Visible)
                animation.Navigate(command);
        }
        else if (roster.Navigate(command))
        {
            SelectDraft();
            preview.Play(roster.Current!);
        }
        if (preview.Visible)
            preview.Update();
    }

    private void Cancel()
    {
        if (confirmation is not null)
            confirmation = null;
        else if (picker is not null)
        {
            if (!picker.Cancel())
                Back();
        }
        else if (field.Editing || editing)
            SetEditing(false);
        else
            Back();
    }

    private void OpenPicker()
    {
        var draft = roster.Current!;
        if (!browsers.TryGetValue(draft.Category, out picker))
        {
            picker = new(draft.Category, ui.Keyboard, key =>
            {
                animation.Append(key);
                SlidePicker(false);
            });
            AddBackButton(picker.Root);
            browsers.Add(draft.Category, picker);
        }
        picker.Open(draft);
        SlidePicker(true);
    }

    private void Back()
    {
        if (picker is not null)
        {
            SlidePicker(false);
            Audio.Play(SFX.ui_main_button_back);
            return;
        }
        if (!isDirty)
        {
            ExitEditor();
            return;
        }

        int invalid = roster.PrepareSave(out var entries, out int empty);
        if (invalid >= 0)
        {
            confirmation = new(PFormat.Format(CultureInfo.CurrentCulture, Local("invalid"), invalid + 1), CloseDialog, Local("continue"),
                (Local("discard"), ExitEditor));
            return;
        }
        string title = empty == 0 ? Local("save_title") : PFormat.Format(CultureInfo.CurrentCulture, Local("empty_title"), empty);
        confirmation = new(title, CloseDialog, Local("continue"),
            (Local(empty == 0 ? "save" : "remove_empty"), () =>
            {
                MiaoNetModule.Instance.SaveEmotes(entries);
                ExitEditor();
            }),
            (Local("discard"), ExitEditor));
    }

    private void ExitEditor()
    {
        ready = false;
        field.Blur();
        FlyOut();
        onBack();
    }

    private void SlidePicker(bool opening)
    {
        ready = false;
        Tween.Set(this, Tween.TweenMode.Oneshot, 0.25f, Ease.QuadInOut, t =>
        {
            pickerProgress = opening ? t.Eased : 1f - t.Eased;
        }).OnComplete = _ =>
        {
            if (!opening)
                picker = null;
            ready = true;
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
        ui.HoverColor = HighlightColor;
        ui.Offset = X - EditorLayout.CenterX - Engine.Width * pickerProgress;
        if (pickerProgress < 1f)
        {
            DrawTitle(Dialog.Clean("miaonet_options_emote_editor"));
            ui.Panel(EditorLayout.RosterPanel);
            ui.Panel(EditorLayout.EditPanel);
            ui.Panel(EditorLayout.PreviewPanel);
            ui.Heading(EditorLayout.EditLeft, EditorLayout.EditWidth, Local("edit"));
            ui.Heading(PreviewLayout.Left, PreviewLayout.Width, Local("preview"));
            page.Render(ui);
        }
        if (pickerProgress > 0f)
        {
            ui.Offset += Engine.Width;
            DrawTitle(Local("pick"));
            ui.Panel(PickerLayout.BrowserPanel);
            ui.Panel(PickerLayout.DetailsPanel);
            picker!.Root.Render(ui);
        }
        confirmation?.Render(ui);
        capture?.Render(ui);
        if (!ui.Keyboard || !ready || capture is not null)
            return;
        if (confirmation is not null || roster.Current is null)
            hints.RenderBasic();
        else if (field.Editing)
            hints.RenderText();
        else if (picker is not null)
            hints.RenderPicker();
        else
            hints.RenderEditor();
    }

    private void DrawTitle(string title)
        => ActiveFont.DrawEdgeOutline(title, ui.At(EditorLayout.CenterX, EditorLayout.TitleY),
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
        }).OnComplete = _ => ready = true;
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
