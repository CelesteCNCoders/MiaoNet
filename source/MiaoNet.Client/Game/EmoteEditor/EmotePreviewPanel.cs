namespace Celeste.Mod.MiaoNet;

internal sealed class EmotePreviewPanel : EditorControl
{
    private const float Duration = 1.6f;
    private readonly EmotePreviewStage stage = new();
    private readonly EditorButton playButton;
    private EmoteDraft? draft;
    private BakedEmoteData? baked;
    private float time = Duration;

    public EmotePreviewPanel(bool useMenuNavigation)
    {
        playButton = new(PreviewLayout.Play, EditorStrings.Local("play"), Play) { Visible = !useMenuNavigation };
        Children.Add(playButton);
    }

    private bool CanPlay => draft is not null && (draft.Frames.Count > 0 || draft.Text.Length > 0);

    public void Bind(EmoteDraft? value)
    {
        if (draft is not null)
            draft.Changed -= Play;
        draft = value;
        if (draft is not null)
            draft.Changed += Play;

        Visible = draft is not null;
        playButton.Enabled = CanPlay;
        Stop();
    }

    public void Play()
    {
        playButton.Enabled = CanPlay;
        if (!playButton.Enabled)
        {
            Stop();
            return;
        }
        baked = draft!.Frames.Count == 0 ? null : new(draft.ToEmoteData());
        time = 0;
    }

    public void Stop()
    {
        baked = null;
        time = Duration;
    }

    public void Update()
    {
        stage.Update(Engine.RawDeltaTime);
        if (time < Duration)
            time += Engine.RawDeltaTime;
    }

    protected override void DrawContent(EditorRenderer renderer, Rectangle area)
    {
        stage.Render(renderer);
        if (time < Duration)
            RenderEmote(renderer);
    }

    private void RenderEmote(EditorRenderer renderer)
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
        GhostEmote.DrawAt(stage.EmotePosition(renderer), baked?.Sample(time), draft!.Text, 1f,
            MiaoNetModule.Settings.EmoteOpacityValue, scale, alpha, clamp: false);
    }
}
