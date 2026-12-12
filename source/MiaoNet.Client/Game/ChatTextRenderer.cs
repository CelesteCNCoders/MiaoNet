using Celeste.Mod.ChatInputBox;

namespace Celeste.Mod.MiaoNet;

internal sealed class ChatTextRenderer : ITextRenderer
{
    public float LineHeight => MiaoNetFont.ENZhsLineHeight;

    public bool CanRender(int character)
        => MiaoNetFont.CanRender(character);

    public Vector2 Measure(string text)
        => MiaoNetFont.Measure(text);

    public void Draw(string text, Vector2 position, Vector2 justify, float scale, Color color)
        => MiaoNetFont.Draw(text, position, justify, Vector2.One * scale, color);

    public void Draw(ChatText text, Vector2 position, float yJustify, float scale, float alpha)
        => MiaoNetFont.Draw(text, position, yJustify, Vector2.One * scale, alpha);
}
