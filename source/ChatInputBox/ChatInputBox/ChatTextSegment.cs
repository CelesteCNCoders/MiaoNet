using System.Diagnostics;

namespace Celeste.Mod.ChatInputBox;

/// <summary>由宿主的绘制器解释样式。普通聊天文本和解析器不会创建此标记。</summary>
public interface IChatTextDecoration { }

[DebuggerDisplay("{Text}")]
public readonly struct ChatTextSegment
{
    public ChatTextStyle Style { get; }

    public Color Color { get; }

    public IChatTextDecoration? Decoration { get; init; }

    public string Text { get; }

    public ChatTextSegment(Color color, string text)
    {
        Style = ChatTextStyle.None;
        Color = color;
        Text = text;
    }

    public ChatTextSegment(ChatTextStyle style, Color color, string text)
    {
        Style = style;
        Color = color;
        Text = text;
    }
}
