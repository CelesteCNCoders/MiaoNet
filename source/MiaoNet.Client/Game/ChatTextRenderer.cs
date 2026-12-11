using Celeste.Mod.ChatInputBox;
using System.Globalization;

namespace Celeste.Mod.MiaoNet;

internal sealed class ChatTextRenderer : ITextRenderer
{
    public float LineHeight => MiaoNetFont.ENZhsLineHeight;

    public bool CanRender(int character)
        => MiaoNetFont.CanRender(character);

    public Vector2 Measure(string text)
    {
        // Skip Emoji.Apply cache for colon-free fragments; Layout measures many.
        // Fragile: orig_Measure must stay emoji-free.
        if (text.IndexOf(':', StringComparison.Ordinal) < 0)
            return MiaoNetFont.ENZhsFontSize.orig_Measure(text);
        return MiaoNetFont.Measure(text);
    }

    public IEnumerable<string> GetTextElements(string text)
    {
        // Split after emoji replacement so Layout cannot break inside :name:.
        TextElementEnumerator elements = StringInfo.GetTextElementEnumerator(Emoji.Apply(text));
        while (elements.MoveNext())
            yield return (string)elements.Current!;
    }

    public void Draw(string text, Vector2 position, Vector2 justify, float scale, Color color)
        => MiaoNetFont.Draw(text, position, justify, Vector2.One * scale, color);

    public void Draw(ChatText text, Vector2 position, float yJustify, float scale, float alpha)
        => MiaoNetFont.Draw(text, position, yJustify, Vector2.One * scale, alpha);
}
