using Celeste.Mod.MiaoNet;

namespace MiaoNet.UnitTest;

[TestClass]
public class ChatFreeTextScannerTest
{
    private static readonly HashSet<string> Emojis = ["joy", "glad"];

    private static IReadOnlyList<ChatLexeme> Scan(string text)
    {
        return ChatFreeTextScanner.Scan(text, Emojis);
    }

    private static List<ChatLexeme> Mentions(string text)
    {
        var mentions = new List<ChatLexeme>();
        foreach (ChatLexeme lexeme in Scan(text))
        {
            if (lexeme.Kind == ChatLexemeKind.Mention)
                mentions.Add(lexeme);
        }
        return mentions;
    }

    private static void AssertLexeme(ChatLexeme lexeme, int start, int length, ChatLexemeKind kind)
    {
        Assert.AreEqual(start, lexeme.Start);
        Assert.AreEqual(length, lexeme.Length);
        Assert.AreEqual(kind, lexeme.Kind);
    }

    private static void AssertSingleMention(string text, int start, int length)
    {
        List<ChatLexeme> mentions = Mentions(text);
        Assert.HasCount(1, mentions);
        AssertLexeme(mentions[0], start, length, ChatLexemeKind.Mention);
    }

    [TestMethod]
    public void PlainText_IsOneLexeme()
    {
        IReadOnlyList<ChatLexeme> lexemes = Scan("hello");

        Assert.HasCount(1, lexemes);
        AssertLexeme(lexemes[0], 0, 5, ChatLexemeKind.Text);
    }

    [TestMethod]
    public void Mention_IsItsOwnLexeme()
    {
        IReadOnlyList<ChatLexeme> lexemes = Scan("hi @bob");

        Assert.HasCount(2, lexemes);
        AssertLexeme(lexemes[0], 0, 3, ChatLexemeKind.Text);
        AssertLexeme(lexemes[1], 3, 4, ChatLexemeKind.Mention);
    }

    [TestMethod]
    public void Emoji_IsItsOwnLexeme()
    {
        IReadOnlyList<ChatLexeme> lexemes = Scan("hi:glad:");

        Assert.HasCount(2, lexemes);
        AssertLexeme(lexemes[0], 0, 2, ChatLexemeKind.Text);
        AssertLexeme(lexemes[1], 2, 6, ChatLexemeKind.Emoji);
    }

    [TestMethod]
    public void UnregisteredEmoji_StaysText()
    {
        IReadOnlyList<ChatLexeme> lexemes = Scan(":nope:nope");

        Assert.HasCount(1, lexemes);
        AssertLexeme(lexemes[0], 0, 10, ChatLexemeKind.Text);
    }

    [TestMethod]
    public void UnclosedEmoji_StaysText()
    {
        IReadOnlyList<ChatLexeme> lexemes = Scan(":jo");

        Assert.HasCount(1, lexemes);
        AssertLexeme(lexemes[0], 0, 3, ChatLexemeKind.Text);
    }

    [TestMethod]
    public void AdjacentEmoji_AreSeparateLexemes()
    {
        IReadOnlyList<ChatLexeme> lexemes = Scan(":glad::joy:");

        Assert.HasCount(2, lexemes);
        AssertLexeme(lexemes[0], 0, 6, ChatLexemeKind.Emoji);
        AssertLexeme(lexemes[1], 6, 5, ChatLexemeKind.Emoji);
    }

    [TestMethod]
    public void UnmatchedColonBeforeEmoji_IsText()
    {
        IReadOnlyList<ChatLexeme> lexemes = Scan("::glad:");

        Assert.HasCount(2, lexemes);
        AssertLexeme(lexemes[0], 0, 1, ChatLexemeKind.Text);
        AssertLexeme(lexemes[1], 1, 6, ChatLexemeKind.Emoji);
    }

    [TestMethod]
    public void ColonsSeparatedByWhitespaceOrAdjacent_DoNotMatchAcrossWordsOrEmpty()
    {
        HashSet<string> emojis = ["glad", " 12", "00 ", ""];
        IReadOnlyList<ChatLexeme> lexemes = ChatFreeTextScanner.Scan("time: 12:00 ::glad:", emojis);

        Assert.HasCount(2, lexemes);
        AssertLexeme(lexemes[0], 0, 13, ChatLexemeKind.Text);
        AssertLexeme(lexemes[1], 13, 6, ChatLexemeKind.Emoji);
    }

    [TestMethod]
    public void LoneAt_StaysText()
    {
        IReadOnlyList<ChatLexeme> lexemes = Scan("hi @ there");

        Assert.HasCount(1, lexemes);
        AssertLexeme(lexemes[0], 0, 10, ChatLexemeKind.Text);
    }

    [TestMethod]
    public void MentionAbsorbsTrailingEmoji()
    {
        IReadOnlyList<ChatLexeme> lexemes = Scan("hi @bob:glad:");

        Assert.HasCount(2, lexemes);
        AssertLexeme(lexemes[0], 0, 3, ChatLexemeKind.Text);
        AssertLexeme(lexemes[1], 3, 10, ChatLexemeKind.Mention);
    }

    [TestMethod]
    public void FirstAtClaimsTheWholeWord()
    {
        IReadOnlyList<ChatLexeme> lexemes = Scan("hi @a@b");

        Assert.HasCount(2, lexemes);
        AssertLexeme(lexemes[0], 0, 3, ChatLexemeKind.Text);
        AssertLexeme(lexemes[1], 3, 4, ChatLexemeKind.Mention);
    }

    [TestMethod]
    public void MentionOpensAtTheFirstAtOfARun_NotOnlyAtItsStart()
    {
        AssertSingleMention("hi@bob", 2, 4);
        AssertSingleMention("你好@aaa", 2, 4);
        AssertSingleMention("(@bob", 1, 4);
    }

    [TestMethod]
    public void TrailingSeparatorEndsTheRun()
    {
        IReadOnlyList<ChatLexeme> lexemes = Scan("hi@bob,");

        Assert.HasCount(2, lexemes);
        AssertLexeme(lexemes[0], 0, 2, ChatLexemeKind.Text);
        AssertLexeme(lexemes[1], 2, 5, ChatLexemeKind.Mention);
    }

    [TestMethod]
    public void LexemesTileTheRange()
    {
        IReadOnlyList<ChatLexeme> lexemes = ChatFreeTextScanner.Scan("hi @bob :glad: yo", Emojis);

        int cursor = 0;
        foreach (ChatLexeme lexeme in lexemes)
        {
            Assert.AreEqual(cursor, lexeme.Start);
            cursor = lexeme.End;
        }
        Assert.AreEqual(17, cursor);
    }

    [TestMethod]
    public void EmptySpan_HasNoLexemes()
    {
        IReadOnlyList<ChatLexeme> lexemes = ChatFreeTextScanner.Scan(ReadOnlySpan<char>.Empty, Emojis);

        Assert.IsEmpty(lexemes);
    }

    [TestMethod]
    public void ScanSlice_ProducesRelativeOffsets()
    {
        IReadOnlyList<ChatLexeme> lexemes = ChatFreeTextScanner.Scan("hi @bob".AsSpan(3, 4), Emojis);

        Assert.HasCount(1, lexemes);
        AssertLexeme(lexemes[0], 0, 4, ChatLexemeKind.Mention);
    }

    [TestMethod]
    public void FindTrailingMentionStart_UsesTheWordStart()
    {
        Assert.AreEqual(0, ChatFreeTextScanner.FindTrailingMentionStart("@void@aaa"));
        Assert.AreEqual(0, ChatFreeTextScanner.FindTrailingMentionStart("@a@b"));
    }

    [TestMethod]
    public void Mention_OpensAtTheFirstAtOfARun()
    {
        AssertSingleMention("hi @bob there", 3, 4);
        AssertSingleMention("@bob hi", 0, 4);
        AssertSingleMention("hi @bob:glad:", 3, 10);
        AssertSingleMention("hi @bob, there", 3, 5);
    }

    [TestMethod]
    public void Mention_MayFollowAnyCharacter()
    {
        AssertSingleMention("hi@bob there", 2, 4);
        AssertSingleMention("(@bob there", 1, 4);
        AssertSingleMention("你好@aaa", 2, 4);
    }

    [TestMethod]
    public void OnlyTheFirstAtOpensTheRun()
    {
        AssertSingleMention("@void@aaa", 0, 9);
        AssertSingleMention("hi @a@b", 3, 4);
    }

    [TestMethod]
    public void NonAsciiWhitespace_DelimitsMention()
    {
        AssertSingleMention("hi\u00A0@bob\u00A0there", 3, 4);
    }

    [TestMethod]
    public void FindTrailingMentionStart_RequiresTheWordToEndThere()
    {
        Assert.AreEqual(3, ChatFreeTextScanner.FindTrailingMentionStart("hi @bob there".AsSpan(0, 7)));
        Assert.AreEqual(-1, ChatFreeTextScanner.FindTrailingMentionStart("hi @bob there".AsSpan(0, 12)));
    }

    [TestMethod]
    public void FindTrailingMentionStart_FindsTheAtAfterAnyCharacter()
    {
        Assert.AreEqual(2, ChatFreeTextScanner.FindTrailingMentionStart("hi@bob"));
    }

    [TestMethod]
    public void FindTrailingMentionStart_TrailingBareAtStartsANewMention()
    {
        Assert.AreEqual(3, ChatFreeTextScanner.FindTrailingMentionStart("hi @"));
        Assert.AreEqual(0, ChatFreeTextScanner.FindTrailingMentionStart("@"));
        Assert.AreEqual(1, ChatFreeTextScanner.FindTrailingMentionStart("x@"));
    }

    [TestMethod]
    public void FindTrailingMentionStart_TextWithoutMentions()
    {
        Assert.AreEqual(-1, ChatFreeTextScanner.FindTrailingMentionStart(""));
        Assert.AreEqual(-1, ChatFreeTextScanner.FindTrailingMentionStart("hello"));
        Assert.AreEqual(-1, ChatFreeTextScanner.FindTrailingMentionStart("hi@bob there".AsSpan(0, 12)));
    }
}
