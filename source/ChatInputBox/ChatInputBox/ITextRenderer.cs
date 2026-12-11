namespace Celeste.Mod.ChatInputBox;

public interface ITextRenderer
{
    float LineHeight { get; }

    bool CanRender(int character);

    Vector2 Measure(string text);

    IEnumerable<string> GetTextElements(string text);

    void Draw(string text, Vector2 position, Vector2 justify, float scale, Color color);

    void Draw(ChatText text, Vector2 position, float yJustify, float scale, float alpha);
}
