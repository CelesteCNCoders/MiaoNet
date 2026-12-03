namespace Celeste.Mod.MiaoNet;

/// <summary>Parses chat input against the command declarations.</summary>
public static class ChatInputParser
{
    public const string CommandPrefix = "/";

    public static ParsedChatInput Parse(string text, IReadOnlyCollection<MiaoNetCommand> commands)
        => Parse(text, commands, static _ => false);

    public static ParsedChatInput Parse(
        string text, IReadOnlyCollection<MiaoNetCommand> commands, Func<string, bool> isEmoji
    )
    {
        // Check whether it is a command line, or plain text.
        if (text.Length == 0 || !text.StartsWith(CommandPrefix, StringComparison.Ordinal))
        {
            List<ChatInputSpan> freeRuns = [];
            AddLexemes(freeRuns, text, 0, text.Length, isEmoji);
            return ParsedChatInput.FreeText(text, freeRuns);
        }

        IReadOnlyList<TextSpan> arguments = ArgumentSpans(text);
        int nameStart = CommandPrefix.Length;
        int nameEnd = arguments[0].End;
        string commandName = text[nameStart..nameEnd];
        MiaoNetCommand? command = MatchCommand(commands, commandName);

        if (command is null)
        {
            // An unknown command is treated as if it declares no segments,
            // and every argument is an overflow argument.
            List<ParsedArgument> overflowArguments = [];
            for (int i = 1; i < arguments.Count; i++)
                overflowArguments.Add(new ParsedArgument(arguments[i].Start, arguments[i].End, null));

            return ParsedChatInput.CommandLine(
                text, commandName, nameEnd, null,
                overflowArguments,
                BuildCommandRuns(text, nameEnd, overflowArguments, isEmoji),
                [new ChatInputDiagnostic(ChatInputDiagnosticKind.UnknownCommand, 0, nameEnd)]);
        }

        List<ChatInputDiagnostic> diagnostics = [];
        IReadOnlyList<ParsedArgument> parsedArguments
            = BuildArguments(arguments, command, text, diagnostics);

        return ParsedChatInput.CommandLine(
            text, commandName, nameEnd, command,
            parsedArguments,
            BuildCommandRuns(text, nameEnd, parsedArguments, isEmoji),
            diagnostics);
    }

    /// <summary>
    /// The whitespace-delimited runs of the line.
    /// The first argument is the command name, with its prefix.
    /// </summary>
    private static IReadOnlyList<TextSpan> ArgumentSpans(string text)
    {
        List<TextSpan> spans = [];
        int start = -1;
        int end = -1;
        for (int i = 0; i < text.Length; i++)
        {
            if (!ChatFreeTextScanner.IsSeparator(text[i]))
            {
                if (start < 0)
                    start = i;
                end = i + 1;
            }
            else if (start >= 0)
            {
                spans.Add(new TextSpan(start, end - start));
                start = -1;
            }
        }
        if (start >= 0)
            spans.Add(new TextSpan(start, end - start));
        return spans;
    }

    public static MiaoNetCommand? MatchCommand(IReadOnlyCollection<MiaoNetCommand> commands, string name)
    {
        foreach (MiaoNetCommand command in commands)
        {
            if (command.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                return command;
            if (command.Aliases is not null)
            {
                foreach (string alias in command.Aliases)
                {
                    if (alias.Equals(name, StringComparison.OrdinalIgnoreCase))
                        return command;
                }
            }
        }
        return null;
    }

    private static IReadOnlyList<ParsedArgument> BuildArguments(
        IReadOnlyList<TextSpan> arguments, MiaoNetCommand command, string text,
        List<ChatInputDiagnostic> diagnostics
    )
    {
        int segmentCount = command.Segments.Count;
        bool captureRest = command.CaptureRestSegments;

        List<ParsedArgument> parsed = [];
        int overflowStart = -1;
        for (int i = 1; i < arguments.Count; i++)
        {
            int slot = i - 1;
            if (captureRest && slot == segmentCount - 1)
            {
                // The last declared slot swallows everything left.
                parsed.Add(new ParsedArgument(
                    arguments[i].Start, arguments[^1].End, command.Segments[slot]));
                break;
            }

            CommandSegmentType? segment = slot < segmentCount ? command.Segments[slot] : null;
            if (segment is null && overflowStart < 0)
                overflowStart = arguments[i].Start;
            parsed.Add(new ParsedArgument(arguments[i].Start, arguments[i].End, segment));
        }

        if (parsed.Count < segmentCount)
            diagnostics.Add(new ChatInputDiagnostic(ChatInputDiagnosticKind.MissingArguments, text.Length, 0));
        else if (overflowStart >= 0)
            diagnostics.Add(new ChatInputDiagnostic(
                ChatInputDiagnosticKind.TooManyArguments, overflowStart, arguments[^1].End - overflowStart));

        return parsed;
    }

    private static IReadOnlyList<ChatInputSpan> BuildCommandRuns(
        string text, int nameEnd,
        IReadOnlyList<ParsedArgument> arguments, Func<string, bool> isEmoji
    )
    {
        List<ChatInputSpan> runs = [new ChatInputSpan(ChatInputSpanKind.CommandName, 0, nameEnd)];
        int cursor = nameEnd;

        foreach (ParsedArgument argument in arguments)
        {
            AddSeparator(runs, cursor, argument.Start);
            if (ParsedArgument.IsFreeTextSegment(argument.SegmentType))
                AddLexemes(runs, text, argument.Start, argument.End, isEmoji);
            else
                runs.Add(new ChatInputSpan(
                    ChatInputSpanKind.Argument, argument.Start, argument.Length, argument.SegmentType));
            cursor = argument.End;
        }

        AddSeparator(runs, cursor, text.Length);
        return runs;
    }

    private static void AddLexemes(
        List<ChatInputSpan> runs, string text, int from, int to, Func<string, bool> isEmoji
    )
    {
        foreach (ChatLexeme lexeme in ChatFreeTextScanner.Scan(text, from, to, isEmoji))
        {
            ChatInputSpanKind kind = lexeme.Kind switch
            {
                ChatLexemeKind.Mention => ChatInputSpanKind.Mention,
                ChatLexemeKind.Emoji => ChatInputSpanKind.Emoji,
                _ => ChatInputSpanKind.Text,
            };
            runs.Add(new ChatInputSpan(kind, lexeme.Start, lexeme.Length));
        }
    }

    private static void AddSeparator(List<ChatInputSpan> runs, int from, int to)
    {
        if (to > from)
            runs.Add(new ChatInputSpan(ChatInputSpanKind.Separator, from, to - from));
    }
}
