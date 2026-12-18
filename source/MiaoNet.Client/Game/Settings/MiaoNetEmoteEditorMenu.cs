namespace Celeste.Mod.MiaoNet;

internal sealed class MiaoNetEmoteEditorMenu : TextMenu
{
    private bool exiting;
    private readonly Button backButton;

    public MiaoNetEmoteEditorMenu(Action onBack)
    {
        Add(new Header(Dialog.Get("miaonet_options_emote_editor")));
        Add(new SubHeader(Dialog.Get("miaonet_options_emote_editor_placeholder")));
        backButton = new Button(Dialog.Get("miaonet_options_emote_editor_back"));
        backButton.Pressed(() =>
        {
            FlyOut();
            onBack();
        });
        Add(backButton);
    }

    public void FlyIn()
    {
        Focused = false;
        float targetX = X;
        float fromX = targetX + Engine.Width;
        X = fromX;
        Tween.Set(this, Tween.TweenMode.Oneshot, 0.25f, Ease.QuadInOut, t =>
        {
            X = MathHelper.Lerp(fromX, targetX, t.Eased);
        }).OnComplete = _ => Focused = true;
    }

    public void FlyOut(Action? onComplete = null)
    {
        if (exiting)
            return;

        exiting = true;
        Focused = false;
        float fromX = X;
        float toX = fromX + Engine.Width;
        Tween.Set(this, Tween.TweenMode.Oneshot, 0.25f, Ease.QuadInOut, t =>
        {
            X = MathHelper.Lerp(fromX, toX, t.Eased);
        }).OnComplete = _ =>
        {
            Close();
            onComplete?.Invoke();
        };
    }
}
