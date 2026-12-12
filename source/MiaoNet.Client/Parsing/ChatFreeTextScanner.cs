namespace Celeste.Mod.MiaoNet;

/// <summary>Classifies free text into mentions, emoji and plain text.</summary>
public static class ChatFreeTextScanner
{
    /// <summary>Whether <paramref name="c"/> separates words.</summary>
    public static bool IsSeparator(char c) => char.IsWhiteSpace(c);

    /// <summary>
    /// Scans <paramref name="text"/> into lexemes that tile <c>0..<paramref name="text"/>.Length</c>.
    /// </summary>
    public static IReadOnlyList<ChatLexeme> Scan(
        ReadOnlySpan<char> text, IReadOnlySet<string>? emojis = null
    )
    {
        List<ChatLexeme> lexemes = [];
        int textStart = 0;
        int i = 0;
        while (i < text.Length)
        {
            char c = text[i];

            // A mention takes the whole run from its first '@'.
            // Special case: a bare trailing '@' stays text.
            if (c == '@')
            {
                int mentionEnd = RunEnd(text, i);
                if (mentionEnd > i + 1)
                {
                    Flush(lexemes, textStart, i);
                    lexemes.Add(new ChatLexeme(ChatLexemeKind.Mention, i, mentionEnd - i));
                    textStart = mentionEnd;
                    i = mentionEnd;
                    continue;
                }
            }

            // A valid emoji consumes the closing ':'.
            // If the name in between ':' is not a valid emoji, the opening ':' stays text,
            // the closing ':' is NOT consumed and eligible as the next opening.
            else if (c == ':' && emojis is { Count: > 0 })
            {
                int close = NextColon(text, i + 1);
                if (close > i + 1 && emojis.Contains(text[(i + 1)..close].ToString()))
                {
                    Flush(lexemes, textStart, i);
                    lexemes.Add(new ChatLexeme(ChatLexemeKind.Emoji, i, close + 1 - i));
                    textStart = close + 1;
                    i = close + 1;
                    continue;
                }
            }

            i++;
        }

        Flush(lexemes, textStart, text.Length);
        return lexemes;
    }

    /// <summary>
    /// The start index of the mention in the trailing word of <paramref name="textBeforeCaret"/>, or <c>-1</c> if none.
    /// Unlike <see cref="Scan"/>, a bare trailing '@' counts as a mention start so completion can fire on it.
    /// </summary>
    public static int FindTrailingMentionStart(ReadOnlySpan<char> textBeforeCaret)
    {
        int start = textBeforeCaret.Length;
        while (start > 0 && !IsSeparator(textBeforeCaret[start - 1]))
            start--;

        for (int i = start; i < textBeforeCaret.Length; i++)
        {
            if (textBeforeCaret[i] == '@')
                return i;
        }
        return -1;
    }

    /// <summary>
    /// The end of the whitespace-delimited run containing <paramref name="index"/>.
    /// </summary>
    private static int RunEnd(ReadOnlySpan<char> text, int index)
    {
        int i = index;
        while (i < text.Length && !IsSeparator(text[i]))
            i++;
        return i;
    }

    private static int NextColon(ReadOnlySpan<char> text, int from)
    {
        for (int i = from; i < text.Length; i++)
        {
            char c = text[i];
            if (c == ':')
                return i;
            if (IsSeparator(c))
                return -1;
        }
        return -1;
    }

    private static void Flush(List<ChatLexeme> lexemes, int start, int end)
    {
        if (end > start)
            lexemes.Add(new ChatLexeme(ChatLexemeKind.Text, start, end - start));
    }
}
