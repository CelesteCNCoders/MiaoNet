using Monocle;

namespace Celeste.Mod.MiaoNet;

internal sealed class PreviewIdle
{
    private static readonly string[] IdleVariants = ["idleA", "idleA", "idleA", "idleA", "idleA", "idleB", "idleB", "idleB", "idleC"];
    private readonly PreviewHair hair = new();
    private readonly Random random = new();
    private Sprite? sprite;
    private float idleTime;

    public void Update(float deltaTime)
    {
        sprite ??= CreateSprite();
        sprite.Update();
        idleTime = sprite.CurrentAnimationID == "idle" ? idleTime + deltaTime : 0f;
        hair.Update(sprite, deltaTime);
    }

    public void Render(EditorRenderer renderer)
    {
        sprite ??= CreateSprite();
        sprite.RenderPosition = renderer.At(PreviewLayout.Center, PreviewLayout.Ground);
        hair.Render(sprite, renderer);
        sprite.Render();
    }

    private Sprite CreateSprite()
    {
        var result = GFX.SpriteBank.Create("player");
        result.Scale = Vector2.One * PreviewLayout.Scale;
        result.UseRawDeltaTime = true;
        result.OnLoop = OnLoop;
        result.Play("idle", true);
        return result;
    }

    private void OnLoop(string animation)
    {
        if (animation != "idle" || idleTime <= 3f || random.Next(5) != 0)
            return;
        sprite!.Play(IdleVariants[random.Next(IdleVariants.Length)]);
    }
}
