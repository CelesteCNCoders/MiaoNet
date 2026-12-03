using System.Collections.Immutable;
using Celeste.Mod.ChatInputBox;

namespace Celeste.Mod.MiaoNet;

/// <summary>Recolors the <c>@mention</c>s of a received message with known names.</summary>
public static class ChatMentionColorizer
{
    public static bool Colorize(
        ImmutableArray<ChatTextSegment>.Builder builder,
        ChatTextSegment segment,
        IReadOnlySet<string> names,
        string? selfName,
        Color mentionColor
    )
    {
        string text = segment.Text;
        if (text.IndexOf('@', StringComparison.Ordinal) < 0)
        {
            builder.Add(segment);
            return false;
        }

        IReadOnlyList<ChatLexeme> lexemes
            = ChatFreeTextScanner.Scan(text, 0, text.Length, static _ => false);

        bool mentionsSelf = false;
        int start = 0;
        foreach (ChatLexeme lexeme in lexemes)
        {
            if (lexeme.Kind != ChatLexemeKind.Mention)
                continue;

            string name = text[(lexeme.Start + 1)..lexeme.End];
            if (!names.Contains(name))
                continue;

            mentionsSelf |= string.Equals(name, selfName, StringComparison.Ordinal);
            if (lexeme.Start > start)
                builder.Add(new ChatTextSegment(segment.Style, segment.Color, text[start..lexeme.Start]));
            builder.Add(new ChatTextSegment(segment.Style, mentionColor, text[lexeme.Start..lexeme.End]));
            start = lexeme.End;
        }

        if (start < text.Length)
            builder.Add(new ChatTextSegment(segment.Style, segment.Color, text[start..]));

        return mentionsSelf;
    }
}
