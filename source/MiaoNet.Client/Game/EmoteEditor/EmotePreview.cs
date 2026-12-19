namespace Celeste.Mod.MiaoNet;

internal sealed class EmotePreview : EditorControl
{
    private readonly EditorButton play;
    private EmoteEditorDraft? draft;

    public EmotePreview(bool keyboard)
    {
        play = new(PreviewLayout.Play, EditorUI.Local("play"), () => Play(draft!)) { Visible = !keyboard };
        Children.Add(play);
    }

    private const float Duration = 1.6f;
    private readonly EmotePreviewStage stage = new();
    private BakedEmoteData? baked;
    private string text = "";
    private float time = Duration;

    public void Stop(EmoteEditorDraft draft)
    {
        this.draft = draft;
        text = draft.Text;
        time = Duration;
    }

    public void Play(EmoteEditorDraft draft)
    {
        baked = draft.Frames.Count == 0 ? null : new(draft.ToEmoteData());
        text = draft.Text;
        time = 0;
    }

    public void Update()
    {
        stage.Update(Engine.RawDeltaTime);
        play.Enabled = draft!.Frames.Count > 0 || draft.Text.Length > 0;
        if (text != draft.Text)
            Play(draft);
        if (time < Duration)
            time += Engine.RawDeltaTime;
    }

    protected override void DrawContent(EditorUI ui, Rectangle area)
    {
        HiresRenderer.EndRender();
        HiresRenderer.BeginRender(sampler: MiaoNetGraphics.HudSampler);
        try
        {
            stage.Render(ui);
            if (time < Duration && baked is not null)
                RenderEmote(ui);
        }
        finally
        {
            HiresRenderer.EndRender();
            HiresRenderer.BeginRender();
        }
        if (time < Duration && baked is null && text.Length > 0)
            RenderEmote(ui);
    }

    private void RenderEmote(EditorUI ui)
    {
        float alpha = 1f;
        float scale = 1f;
        if (time < 0.1f)
        {
            alpha = Ease.CubeOut(time / 0.1f);
            scale = Ease.ElasticOut(time / 0.1f);
        }
        else if (time >= 1.1f)
        {
            float exit = Ease.CubeIn(time - 0.6f);
            alpha = 1f - exit;
            scale = 1f - 0.25f * exit;
        }
        GhostEmote.DrawAt(stage.EmotePosition(ui), baked?.Sample(time), text, 1f, MiaoNetModule.Settings.EmoteOpacityValue, scale, alpha, clamp: false);
    }
}
