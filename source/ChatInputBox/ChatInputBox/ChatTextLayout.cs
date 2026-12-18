using System.Collections.Immutable;

namespace Celeste.Mod.ChatInputBox;

public sealed class ChatTextLayout
{
    public ImmutableArray<ChatTextLine> Lines { get; }

    public float Width { get; }

    public float Height { get; }

    public ChatTextLayout(ImmutableArray<ChatTextLine> lines, float width, float height)
    {
        Lines = lines;
        Width = width;
        Height = height;
    }
}

public readonly record struct ChatTextLine(ChatText Text, float Width);
