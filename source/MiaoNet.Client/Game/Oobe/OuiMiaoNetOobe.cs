using System.Collections;
using Celeste.Mod.UI;
using Microsoft.Xna.Framework.Input;

namespace Celeste.Mod.MiaoNet;

/// <summary>
/// The first-run onboarding tour of MiaoNet, following the community getting-started guide.
/// <para>
/// It is shown once, the first time the overworld is entered (see <see cref="MiaoNetModule"/>),
/// and can be reopened later from the MiaoNet options.
/// Every step is a single page, and pages slide horizontally when switching.
/// </para>
/// <para>
/// Pages that show screenshots are split into two columns: this Oui draws the screenshots and
/// the explanations into the left column, while the right column is a <see cref="TextMenu"/>
/// holding only the interactive items and the navigation. Keeping the menu that short means the
/// vanilla selection based scrolling is always enough for it.
/// Pages without screenshots keep the vanilla centered menu.
/// </para>
/// <para>
/// The screenshots listed in <see cref="OobeScreenshots"/> are loaded while the tour is open,
/// and disposed again when it is left.
/// </para>
/// </summary>
public sealed class OuiMiaoNetOobe : Oui
{
    #region Layout

    private const float Duration = 0.25f;

    // positions used while pages slide in and out
    private const float OffScreenLeftX = -1920f;
    private const float OffScreenRightX = 2880f;

    #endregion

    private readonly OobeMenuFactory menuFactory;
    private readonly OobeScreenshotStore screenshots = new();
    private float fade;
    private TextMenu? menu;
    private OobeStep step;
    private bool fromModOptions;
    private bool previousShowInputUI;

    // the left panel of the current page, plus the one still sliding out during a transition
    private OobePanelLayout.Panel? panel;
    private OobePanelLayout.Panel? outGoingPanel;
    private float panelAlpha = 1f;
    private float outGoingPanelAlpha;
    private float panelOffsetX;
    private float outGoingPanelOffsetX;

    // where the menu of the current page sits while it is on screen: the panel is offset by
    // the same amount, so that a page slides as one piece
    private float menuHomeX = 960f;

    public OuiMiaoNetOobe()
    {
        menuFactory = new OobeMenuFactory(GoTo, Exit, MenuMiaoNetOptions.OpenEmoteEditor);
    }

    #region Lifecycle

    public override IEnumerator Enter(Oui from)
    {
        Overworld.Maddy.Hide();
        previousShowInputUI = Overworld.ShowInputUI;
        Overworld.ShowInputUI = true;
        fromModOptions = from is OuiModOptions;

        screenshots.Load();

        Visible = true;
        fade = 0f;
        step = OobeStep.Welcome;
        panel = OobePanelLayout.Build(step, screenshots.Images);
        outGoingPanel = null;
        panelAlpha = 0f;

        menu = menuFactory.Create(step);
        menu.Focused = false;
        menu.Alpha = 0f;
        menuHomeX = menu.Position.X;
        menu.X = OffScreenRightX;
        Scene.Add(menu);

        yield return Slide(menu, OffScreenRightX, menuHomeX, 0f, 1f, t => Ease.CubeOut(t), t =>
        {
            fade = t;
            panelAlpha = t;
            panelOffsetX = menu.X - menuHomeX;
        });
        menu.Focused = true;
    }

    public override IEnumerator Leave(Oui next)
    {
        if (menu is not null)
        {
            menu.Focused = false;
            yield return Slide(menu, menu.X, OffScreenLeftX, menu.Alpha, 0f, t => Ease.CubeIn(t), t =>
            {
                fade = 1f - t;
                panelAlpha = 1f - t;
                panelOffsetX = menu.X - menuHomeX;
            });
            Scene.Remove(menu);
            menu = null;
        }

        fade = 0f;
        Visible = false;
        panel = null;
        outGoingPanel = null;
        panelAlpha = 1f;
        panelOffsetX = 0f;
        outGoingPanelOffsetX = 0f;
        Overworld.ShowInputUI = previousShowInputUI;
        screenshots.Dispose();
        MiaoNetModule.Instance.SaveSettings();
    }

    public override void Update()
    {
        // the menu itself has no cancel callback, so the tour handles "go back" on its own
        if (menu is not null && menu.Focused && Selected && Input.MenuCancel.Pressed)
        {
            if ((int)step > (int)OobeStep.Welcome)
                GoTo(OobeStepCatalog.Previous(step), back: true);
            else
                Exit();
        }

        base.Update();
    }

    public override void Render()
    {
        Draw.Rect(-10f, -10f, 1920f + 10f * 2f, 1080f + 10f * 2f, Color.Black * fade);

        // the panels are drawn by this Oui itself, so they stay behind the menu of the page,
        // and they slide and fade together with it
        outGoingPanel?.Draw(outGoingPanelAlpha, outGoingPanelOffsetX);
        panel?.Draw(panelAlpha, panelOffsetX);

        base.Render();
    }

    #endregion

    #region Navigation

    private void GoTo(OobeStep target, bool back = false)
    {
        if (menu is null || (int)target < (int)OobeStep.Welcome || (int)target > (int)OobeStep.Finish)
            return;

        Add(new Coroutine(TransitionRoutine(target, back)));
    }

    private IEnumerator TransitionRoutine(OobeStep target, bool back)
    {
        var old = menu!;
        var next = menuFactory.Create(target);

        var oldFromX = old.X;
        var oldToX = back ? OffScreenRightX : OffScreenLeftX;
        var nextFromX = back ? OffScreenLeftX : OffScreenRightX;
        var nextToX = next.Position.X;

        old.Focused = false;
        next.Focused = false;
        next.Alpha = 0f;
        next.X = nextFromX;
        Scene.Add(next);

        // a page is drawn by two entities (this Oui for the panel, the menu), so both have to
        // travel by the same amount to look like one piece
        float oldHomeX = menuHomeX;
        outGoingPanel = panel;
        outGoingPanelAlpha = 1f;
        outGoingPanelOffsetX = 0f;
        panel = OobePanelLayout.Build(target, screenshots.Images);
        panelAlpha = 0f;
        panelOffsetX = nextFromX - nextToX;

        Audio.Play(back ? SFX.ui_main_whoosh_list_out : SFX.ui_main_whoosh_list_in);

        for (float p = 0f; p < 1f; p += Engine.DeltaTime / Duration)
        {
            var t = Ease.CubeInOut(p);
            old.X = MathHelper.Lerp(oldFromX, oldToX, t);
            old.Alpha = 1f - t;
            next.X = MathHelper.Lerp(nextFromX, nextToX, t);
            next.Alpha = t;
            outGoingPanelAlpha = 1f - t;
            outGoingPanelOffsetX = old.X - oldHomeX;
            panelAlpha = t;
            panelOffsetX = next.X - nextToX;
            yield return null;
        }

        old.RemoveSelf();
        next.X = nextToX;
        next.Alpha = 1f;
        menu = next;
        menuHomeX = nextToX;
        step = target;
        next.Focused = true;
        outGoingPanel = null;
        outGoingPanelAlpha = 0f;
        outGoingPanelOffsetX = 0f;
        panelAlpha = 1f;
        panelOffsetX = 0f;
    }

    private void Exit()
    {
        if (!fromModOptions)
        {
            var context = MiaoNetModule.Instance.MiaoNetContext;
            if (MiaoNetModule.Settings.ConnectOnGameStart && !context.HasConnection)
            {
                // Overworld_Begin skipped connect-on-start because it showed the OOBE instead
                Entity entity = new();
                Alarm.Set(entity, 4f, () =>
                {
                    context.Connect();
                    entity.RemoveSelf();
                });
                Overworld.Add(entity);
            }
        }

        if (fromModOptions)
            Overworld.Goto<OuiModOptions>();
        else
            Overworld.Goto<OuiMainMenu>();
    }

    private static IEnumerator Slide(
        TextMenu target,
        float fromX, float toX,
        float fromAlpha, float toAlpha,
        Func<float, float> ease,
        Action<float> onProgress)
    {
        for (float p = 0f; p < 1f; p += Engine.DeltaTime / Duration)
        {
            var t = ease(p);
            target.X = MathHelper.Lerp(fromX, toX, t);
            target.Alpha = MathHelper.Lerp(fromAlpha, toAlpha, t);
            onProgress(t);
            yield return null;
        }

        target.X = toX;
        target.Alpha = toAlpha;
        onProgress(1f);
    }

    #endregion

}
