using Celeste.Mod.MiaoNet;

namespace MiaoNet.UnitTest;

[TestClass]
public class ChatInputParserTest
{
    private static readonly MiaoNetCommand CmdHelp = new("help", ["h"], [], false, null!);
    private static readonly MiaoNetCommand CmdSay = new("say", null, [CommandSegmentType.Text], true, null!);
    private static readonly MiaoNetCommand CmdWhisper
        = new("whisper", ["w"], [CommandSegmentType.Player, CommandSegmentType.Text], true, null!);
    private static readonly MiaoNetCommand CmdChat
        = new("chat", ["c"], [CommandSegmentType.ChatChannelType], false, null!);
    private static readonly MiaoNetCommand CmdChannel
        = new("channel", ["join"], [CommandSegmentType.Channel], true, null!);
    private static readonly MiaoNetCommand CmdTest
        = new("test", null, [CommandSegmentType.Text, CommandSegmentType.Text], false, null!);

    private static readonly IReadOnlyCollection<MiaoNetCommand> Commands
        = [CmdHelp, CmdSay, CmdWhisper, CmdChat, CmdChannel, CmdTest];

    private static readonly HashSet<string> Emojis = ["joy", "glad"];

    private static ParsedChatInput Parse(string text)
    {
        return ChatInputParser.Parse(text, Commands, Emojis);
    }

    private static void AssertArgument(ParsedArgument argument, int start, int end, CommandSegmentType? segmentType)
    {
        Assert.AreEqual(start, argument.Start);
        Assert.AreEqual(end, argument.End);
        Assert.AreEqual(segmentType, argument.SegmentType);
    }

    private static void AssertLexemeRun(ChatInputSpan run, int start, int length, ChatInputSpanKind kind)
    {
        Assert.AreEqual(start, run.Start);
        Assert.AreEqual(length, run.Length);
        Assert.AreEqual(kind, run.Kind);
    }

    [TestMethod]
    public void EmptyText_IsFreeText()
    {
        ParsedChatInput parsed = Parse("");

        Assert.AreEqual(ChatInputKind.FreeText, parsed.Kind);
        Assert.IsNull(parsed.Command);
        Assert.IsEmpty(parsed.Arguments);
        Assert.IsEmpty(parsed.Diagnostics);
    }

    [TestMethod]
    public void PlainText_HasNoCommand_AndCoversTheWholeLine()
    {
        ParsedChatInput parsed = Parse("hello there");

        Assert.AreEqual(ChatInputKind.FreeText, parsed.Kind);
        Assert.IsNull(parsed.Command);
        Assert.AreEqual(string.Empty, parsed.CommandName);
        Assert.AreEqual(0, parsed.Runs[0].Start);
    }

    [TestMethod]
    public void PlainText_StillRecognizesMentionAndEmoji()
    {
        ParsedChatInput parsed = Parse("hi @bob :glad:");

        Assert.HasCount(4, parsed.Runs);
        AssertLexemeRun(parsed.Runs[0], 0, 3, ChatInputSpanKind.Text);
        AssertLexemeRun(parsed.Runs[1], 3, 4, ChatInputSpanKind.Mention);
        AssertLexemeRun(parsed.Runs[2], 7, 1, ChatInputSpanKind.Text);
        AssertLexemeRun(parsed.Runs[3], 8, 6, ChatInputSpanKind.Emoji);
    }

    [TestMethod]
    public void CommandName_EndsAtFirstWhitespace()
    {
        ParsedChatInput parsed = Parse("/whisper Alice hi");

        Assert.AreEqual(ChatInputKind.Command, parsed.Kind);
        Assert.AreEqual("whisper", parsed.CommandName);
        Assert.AreEqual(8, parsed.CommandNameEnd);
        Assert.AreSame(CmdWhisper, parsed.Command);
    }

    [TestMethod]
    public void CommandName_EndsAtEndOfText_WhenNoWhitespace()
    {
        ParsedChatInput parsed = Parse("/help");

        Assert.AreEqual("help", parsed.CommandName);
        Assert.AreEqual(5, parsed.CommandNameEnd);
        Assert.IsEmpty(parsed.Arguments);
    }

    [TestMethod]
    public void Alias_MatchesCommand()
    {
        Assert.AreSame(CmdWhisper, Parse("/w Alice hi").Command);
    }

    [TestMethod]
    public void CommandName_IsCaseInsensitive()
    {
        Assert.AreSame(CmdSay, Parse("/Say hello").Command);
    }

    [TestMethod]
    public void AnyWhitespace_EndsCommandName()
    {
        ParsedChatInput parsed = Parse("/w\u00A0Alice hi");

        Assert.AreEqual("w", parsed.CommandName);
        Assert.AreEqual(2, parsed.CommandNameEnd);
        Assert.HasCount(2, parsed.Arguments);
    }

    [TestMethod]
    public void TypedArgument_KeepsItsLiteralCharacters()
    {
        ParsedChatInput parsed = Parse("/w :glad:glad:glad: hi");

        ParsedArgument player = parsed.Arguments[0];
        Assert.AreEqual(CommandSegmentType.Player, player.SegmentType);

        ChatInputSpan playerRun = default;
        bool foundPlayerRun = false;
        foreach (ChatInputSpan run in parsed.Runs)
        {
            if (run.Start == player.Start)
            {
                playerRun = run;
                foundPlayerRun = true;
                break;
            }
        }
        Assert.IsTrue(foundPlayerRun);
        Assert.AreEqual(ChatInputSpanKind.Argument, playerRun.Kind,
            "a typed slot must not be scanned for mentions or emoji");
        Assert.AreEqual(player.End, playerRun.End);
        Assert.AreEqual(":glad:glad:glad:", parsed.Text.Substring(player.Start, player.Length));
    }

    [TestMethod]
    public void FreeTextArgument_IsScanned()
    {
        ParsedChatInput parsed = Parse("/say hello @bob :glad:");

        ParsedArgument text = parsed.Arguments[0];
        Assert.AreEqual(CommandSegmentType.Text, text.SegmentType);
        Assert.IsTrue(text.IsFreeText);

        List<ChatInputSpan> lexemeRuns = [];
        foreach (ChatInputSpan run in parsed.Runs)
        {
            bool insideText = run.Start >= text.Start && run.End <= text.End;
            bool isLexeme = run.Kind == ChatInputSpanKind.Text
                || run.Kind == ChatInputSpanKind.Mention
                || run.Kind == ChatInputSpanKind.Emoji;
            if (insideText && isLexeme)
                lexemeRuns.Add(run);
        }

        Assert.HasCount(4, lexemeRuns);
        AssertLexemeRun(lexemeRuns[0], 5, 6, ChatInputSpanKind.Text);
        AssertLexemeRun(lexemeRuns[1], 11, 4, ChatInputSpanKind.Mention);
        AssertLexemeRun(lexemeRuns[2], 15, 1, ChatInputSpanKind.Text);
        AssertLexemeRun(lexemeRuns[3], 16, 6, ChatInputSpanKind.Emoji);
    }

    [TestMethod]
    public void CaptureRest_SwallowsRemainingWords()
    {
        ParsedChatInput parsed = Parse("/w Alice hi there");

        Assert.HasCount(2, parsed.Arguments);
        AssertArgument(parsed.Arguments[0], 3, 8, CommandSegmentType.Player);
        AssertArgument(parsed.Arguments[1], 9, 17, CommandSegmentType.Text);
    }

    [TestMethod]
    public void CaptureRest_KeepsInteriorWhitespace()
    {
        ParsedChatInput parsed = Parse("/say hello   world");

        ParsedArgument text = parsed.Arguments[0];
        Assert.AreEqual(5, text.Start);
        Assert.AreEqual(18, text.End);
    }

    [TestMethod]
    public void CaptureRest_ExcludesTrailingWhitespace()
    {
        ParsedChatInput parsed = Parse("/channel foo   ");

        Assert.HasCount(1, parsed.Arguments);
        Assert.AreEqual(3, parsed.Arguments[0].Length);
    }

    [TestMethod]
    public void Arguments_SkipSeparatorWhitespace()
    {
        ParsedChatInput parsed = Parse("/w  Alice   hi");

        Assert.HasCount(2, parsed.Arguments);
        Assert.AreEqual(4, parsed.Arguments[0].Start);
        Assert.AreEqual(9, parsed.Arguments[0].End);
        Assert.AreEqual(12, parsed.Arguments[1].Start);
        Assert.AreEqual(14, parsed.Arguments[1].End);
    }

    [TestMethod]
    public void ExtraArguments_HaveNoSegment()
    {
        ParsedChatInput parsed = Parse("/chat global extra");

        Assert.HasCount(2, parsed.Arguments);
        Assert.AreEqual(CommandSegmentType.ChatChannelType, parsed.Arguments[0].SegmentType);
        Assert.IsFalse(parsed.Arguments[0].IsOverflow);

        Assert.IsTrue(parsed.Arguments[1].IsOverflow);
        Assert.IsNull(parsed.Arguments[1].SegmentType);
    }

    [TestMethod]
    public void ExtraArguments_AreTooManyArguments()
    {
        ParsedChatInput parsed = Parse("/chat global extra");

        Assert.HasCount(1, parsed.Diagnostics);
        Assert.AreEqual(ChatInputDiagnosticKind.TooManyArguments, parsed.Diagnostics[0].Kind);
    }

    [TestMethod]
    public void TooManyArgumentsDiagnostic_CoversTheSurplusArguments()
    {
        ChatInputDiagnostic diagnostic = Parse("/chat global extra words").Diagnostics[0];

        Assert.AreEqual(ChatInputDiagnosticKind.TooManyArguments, diagnostic.Kind);
        Assert.AreEqual(13, diagnostic.Start);
        Assert.AreEqual(11, diagnostic.Length);
    }

    [TestMethod]
    public void ExtraArguments_ForACommandWithoutSegments_AreTooMany()
    {
        ParsedChatInput parsed = Parse("/help extra");

        Assert.HasCount(1, parsed.Diagnostics);
        Assert.AreEqual(ChatInputDiagnosticKind.TooManyArguments, parsed.Diagnostics[0].Kind);
    }

    [TestMethod]
    public void MissingArguments_IsADiagnostic()
    {
        ParsedChatInput parsed = Parse("/test foo");

        Assert.HasCount(1, parsed.Diagnostics);
        Assert.AreEqual(ChatInputDiagnosticKind.MissingArguments, parsed.Diagnostics[0].Kind);
    }

    [TestMethod]
    public void MissingArguments_SitsAtEndOfText()
    {
        ChatInputDiagnostic diagnostic = Parse("/test foo").Diagnostics[0];

        Assert.AreEqual(9, diagnostic.Start);
        Assert.AreEqual(0, diagnostic.Length);
    }

    [TestMethod]
    public void CommandWithNoSegments_HasNoDiagnostics()
    {
        ParsedChatInput parsed = Parse("/help");

        Assert.IsEmpty(parsed.Diagnostics);
    }

    [TestMethod]
    public void MissingArguments_ForTrailingSpaceOnly()
    {
        ParsedChatInput parsed = Parse("/say ");

        Assert.HasCount(1, parsed.Diagnostics);
        Assert.AreEqual(ChatInputDiagnosticKind.MissingArguments, parsed.Diagnostics[0].Kind);
    }

    [TestMethod]
    public void SatisfiedCommand_HasNoDiagnostics()
    {
        ParsedChatInput parsed = Parse("/w Alice hi");

        Assert.IsEmpty(parsed.Diagnostics);
    }

    [TestMethod]
    public void UnknownCommand_IsStillACommandLine()
    {
        ParsedChatInput parsed = Parse("/unknown hi");

        Assert.AreEqual(ChatInputKind.Command, parsed.Kind);
        Assert.AreEqual("unknown", parsed.CommandName);
        Assert.AreEqual(8, parsed.CommandNameEnd);
        Assert.IsNull(parsed.Command);
    }

    [TestMethod]
    public void UnknownCommand_ArgumentsAreAllOverflow()
    {
        ParsedChatInput parsed = Parse("/unknown hi there");

        Assert.HasCount(2, parsed.Arguments);
        AssertArgument(parsed.Arguments[0], 9, 11, null);
        AssertArgument(parsed.Arguments[1], 12, 17, null);
        foreach (ParsedArgument argument in parsed.Arguments)
            Assert.IsTrue(argument.IsOverflow);
    }

    [TestMethod]
    public void UnknownCommand_ArgumentsAreNotScanned()
    {
        ParsedChatInput parsed = Parse("/unknown hi @bob :glad:");

        Assert.HasCount(3, parsed.Arguments);
        Assert.AreEqual("hi", parsed.Text.Substring(parsed.Arguments[0].Start, parsed.Arguments[0].Length));
        Assert.AreEqual("@bob", parsed.Text.Substring(parsed.Arguments[1].Start, parsed.Arguments[1].Length));
        Assert.AreEqual(":glad:", parsed.Text.Substring(parsed.Arguments[2].Start, parsed.Arguments[2].Length));

        Assert.HasCount(7, parsed.Runs);
        Assert.AreEqual(ChatInputSpanKind.CommandName, parsed.Runs[0].Kind);
        Assert.AreEqual(ChatInputSpanKind.Separator, parsed.Runs[1].Kind);
        Assert.AreEqual(ChatInputSpanKind.Argument, parsed.Runs[2].Kind);
        Assert.AreEqual(ChatInputSpanKind.Separator, parsed.Runs[3].Kind);
        Assert.AreEqual(ChatInputSpanKind.Argument, parsed.Runs[4].Kind);
        Assert.AreEqual(ChatInputSpanKind.Separator, parsed.Runs[5].Kind);
        Assert.AreEqual(ChatInputSpanKind.Argument, parsed.Runs[6].Kind);
    }

    [TestMethod]
    public void UnknownCommand_IsReportedAsADiagnostic()
    {
        ParsedChatInput parsed = Parse("/unknown hi");

        Assert.HasCount(1, parsed.Diagnostics);
        Assert.AreEqual(ChatInputDiagnosticKind.UnknownCommand, parsed.Diagnostics[0].Kind);
    }

    [TestMethod]
    public void UnknownCommandDiagnostic_CoversTheCommandName()
    {
        ChatInputDiagnostic diagnostic = Parse("/unknown hi").Diagnostics[0];

        Assert.AreEqual(0, diagnostic.Start);
        Assert.AreEqual(8, diagnostic.Length);
    }

    [TestMethod]
    public void UnknownCommand_WithoutArguments_HasOnlyTheCommandName()
    {
        ParsedChatInput parsed = Parse("/unknown");

        Assert.AreEqual(ChatInputKind.Command, parsed.Kind);
        Assert.HasCount(1, parsed.Runs);
        Assert.AreEqual(ChatInputSpanKind.CommandName, parsed.Runs[0].Kind);
        Assert.AreEqual(8, parsed.Runs[0].End);
    }

    [TestMethod]
    public void JustPrefix_IsAnUnknownCommandWithAnEmptyName()
    {
        ParsedChatInput parsed = Parse("/");

        Assert.AreEqual(ChatInputKind.Command, parsed.Kind);
        Assert.AreEqual(string.Empty, parsed.CommandName);
        Assert.IsNull(parsed.Command);
    }

    [TestMethod]
    public void ParseWithoutEmoji_LeavesColonText()
    {
        ParsedChatInput parsed = ChatInputParser.Parse("/say :glad:", Commands);

        bool hasEmoji = false;
        foreach (ChatInputSpan run in parsed.Runs)
        {
            if (run.Kind == ChatInputSpanKind.Emoji)
                hasEmoji = true;
        }
        Assert.IsFalse(hasEmoji);
    }

    [TestMethod]
    public void Runs_TileTheWholeLine_ForEachInputShape()
    {
        foreach (string text in new[] { "hi @bob :glad:", "/w Alice hi there", "/unknown hi @bob :glad:", "/help" })
            AssertRunsTile(Parse(text), text);
    }

    private static void AssertRunsTile(ParsedChatInput parsed, string text)
    {
        int cursor = 0;
        foreach (ChatInputSpan run in parsed.Runs)
        {
            Assert.AreEqual(cursor, run.Start, "each run must start where the previous one ended");
            Assert.IsGreaterThan(0, run.Length, "runs must be non-empty");
            cursor = run.End;
        }
        Assert.AreEqual(text.Length, cursor, "runs must cover the whole line");
    }

    [TestMethod]
    public void Arguments_DoNotOverlap_AndAreInOrder()
    {
        ParsedChatInput parsed = Parse("/w Alice hi there");

        int previousEnd = parsed.CommandNameEnd;
        foreach (ParsedArgument argument in parsed.Arguments)
        {
            Assert.IsGreaterThanOrEqualTo(previousEnd, argument.Start, "arguments must be in order");
            Assert.IsGreaterThan(argument.Start, argument.End, "arguments must be non-empty");
            previousEnd = argument.End;
        }
    }

    [TestMethod]
    public void ArgumentAt_IsNullOutsideCommandArguments()
    {
        Assert.IsNull(Parse("hello").ArgumentAt(5));
        Assert.IsNull(Parse("/help").ArgumentAt(5));
    }

    [TestMethod]
    public void ArgumentAt_ReturnsTheArgumentUnderTheCaret()
    {
        ParsedChatInput parsed = Parse("/w Alice hi there");

        AssertArgument(parsed.ArgumentAt(5)!.Value, 3, 8, CommandSegmentType.Player);
        AssertArgument(parsed.ArgumentAt(10)!.Value, 9, 17, CommandSegmentType.Text);
    }

    [TestMethod]
    public void ArgumentAt_TrailingSpace_YieldsTheNextEmptySlot()
    {
        ParsedChatInput parsed = Parse("/w Alice ");

        AssertArgument(parsed.ArgumentAt(9)!.Value, 9, 9, CommandSegmentType.Text);
    }

    [TestMethod]
    public void ArgumentAt_TrailingSpacePastLastSegment_IsOverflow()
    {
        ParsedChatInput parsed = Parse("/w Alice hi ");

        ParsedArgument slot = parsed.ArgumentAt(12)!.Value;
        Assert.IsTrue(slot.IsOverflow);
        Assert.AreEqual(12, slot.Start);
        Assert.AreEqual(12, slot.End);
    }
}
