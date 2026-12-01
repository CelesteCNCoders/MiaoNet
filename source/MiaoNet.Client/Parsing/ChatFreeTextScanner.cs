using System.Diagnostics;

namespace Celeste.Mod.MiaoNet;

/// <summary>Classifies free text into mentions, emoji and plain text.</summary>
public static class ChatFreeTextScanner
{
    /// <summary>Whether <paramref name="c"/> separates words.</summary>
    public static bool IsSeparator(char c) => char.IsWhiteSpace(c);

    /// <summary>
    /// Scans <paramref name="text"/>[<paramref name="from"/>..<paramref name="to"/>)
    /// into lexemes that tile it.
    /// </summary>
    public static IReadOnlyList<ChatLexeme> Scan(
        string text, int from, int to, Func<string, bool> isEmoji
    )
    {
        Debug.Assert(0 <= from && from <= to && to <= text.Length);

        List<ChatLexeme> lexemes = [];
        int textStart = from;
        int i = from;
        while (i < to)
        {
            char c = text[i];

            // A mention takes the whole run from its first '@'.
            // Special case: a bare trailing '@' stays text.
            if (c == '@')
            {
                int mentionEnd = RunEnd(text, i, to);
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
            else if (c == ':')
            {
                int close = NextColon(text, i + 1, to);
                if (close >= 0 && isEmoji(text[(i + 1)..close]))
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

        Flush(lexemes, textStart, to);
        return lexemes;
    }

    /// <summary>
    /// The start of the mention ending at <paramref name="end"/>, or <c>-1</c> if none.
    /// Unlike <see cref="Scan"/>, a bare trailing '@' counts as a mention start,
    /// so completion can fire on it.
    /// </summary>
    public static int MentionStartEndingAt(string text, int end)
    {
        int start = end;
        while (start > 0 && !IsSeparator(text[start - 1]))
            start--;

        for (int i = start; i < end; i++)
        {
            if (text[i] == '@')
                return i;
        }
        return -1;
    }

    /// <summary>
    /// The end of the whitespace-delimited run containing <paramref name="index"/>.
    /// </summary>
    private static int RunEnd(string text, int index, int limit)
    {
        int i = index;
        while (i < limit && !IsSeparator(text[i]))
            i++;
        return i;
    }

    private static int NextColon(string text, int from, int limit)
    {
        for (int i = from; i < limit; i++)
        {
            if (text[i] == ':')
                return i;
        }
        return -1;
    }

    private static void Flush(List<ChatLexeme> lexemes, int start, int end)
    {
        if (end > start)
            lexemes.Add(new ChatLexeme(ChatLexemeKind.Text, start, end - start));
    }
}
