using System.Collections.Immutable;
using Celeste.Mod.ChatInputBox;
using Celeste.Mod.MiaoNet;

namespace MiaoNet.UnitTest;

[TestClass]
public class ChatMentionColorizerTest
{
    private static readonly Color DefaultColor = new(255, 255, 255);
    private static readonly Color MentionColor = new(1, 2, 3);

    private static ImmutableArray<ChatTextSegment> Split(
        string text, string? selfName, out bool mentionsSelf, params string[] names
    )
    {
        var builder = ImmutableArray.CreateBuilder<ChatTextSegment>();
        var segment = new ChatTextSegment(DefaultColor, text);
        mentionsSelf = ChatMentionColorizer.Colorize(
            builder,
            segment,
            new HashSet<string>(names, StringComparer.Ordinal),
            selfName,
            MentionColor
        );
        return builder.ToImmutable();
    }

    private static string[] Texts(ImmutableArray<ChatTextSegment> segments)
    {
        var texts = new string[segments.Length];
        for (int i = 0; i < segments.Length; i++)
            texts[i] = segments[i].Text;
        return texts;
    }

    [TestMethod]
    public void WholeWordMention_IsColored_NotSelf()
    {
        ImmutableArray<ChatTextSegment> segments = Split("hi @bob there", null, out bool mentionsSelf, "bob");

        Assert.IsFalse(mentionsSelf);
        CollectionAssert.AreEqual(new[] { "hi ", "@bob", " there" }, Texts(segments));
        Assert.AreEqual(DefaultColor, segments[0].Color);
        Assert.AreEqual(MentionColor, segments[1].Color);
        Assert.AreEqual(DefaultColor, segments[2].Color);
    }

    [TestMethod]
    public void SelfMention_ReportsMentionsSelf()
    {
        ImmutableArray<ChatTextSegment> segments = Split("hello @bob", "bob", out bool mentionsSelf, "bob");

        Assert.IsTrue(mentionsSelf);
        CollectionAssert.AreEqual(new[] { "hello ", "@bob" }, Texts(segments));
        Assert.AreEqual(MentionColor, segments[segments.Length - 1].Color);
    }

    [TestMethod]
    public void MentionAtStartOfText_Matches()
    {
        ImmutableArray<ChatTextSegment> segments = Split("@bob hi", null, out bool mentionsSelf, "bob");

        Assert.IsFalse(mentionsSelf);
        CollectionAssert.AreEqual(new[] { "@bob", " hi" }, Texts(segments));
        Assert.AreEqual(MentionColor, segments[0].Color);
    }

    [TestMethod]
    public void TrailingPunctuation_IsNotAMention()
    {
        ImmutableArray<ChatTextSegment> segments = Split("thanks @bob!", null, out bool mentionsSelf, "bob");

        Assert.IsFalse(mentionsSelf);
        CollectionAssert.AreEqual(new[] { "thanks @bob!" }, Texts(segments));
        Assert.AreEqual(DefaultColor, segments[0].Color);
    }

    [TestMethod]
    public void Matching_IsCaseSensitive()
    {
        ImmutableArray<ChatTextSegment> lower = Split("@bob", null, out _, "bob");
        Assert.AreEqual(MentionColor, lower[0].Color);

        ImmutableArray<ChatTextSegment> upper = Split("@Bob", null, out bool upperMentionsSelf, "bob");
        Assert.IsFalse(upperMentionsSelf);
        CollectionAssert.AreEqual(new[] { "@Bob" }, Texts(upper));
        Assert.AreEqual(DefaultColor, upper[0].Color);
    }

    [TestMethod]
    public void MentionMayFollowAnyCharacter()
    {
        ImmutableArray<ChatTextSegment> segments = Split("hi@bob there", "bob", out bool mentionsSelf, "bob");

        Assert.IsTrue(mentionsSelf);
        CollectionAssert.AreEqual(new[] { "hi", "@bob", " there" }, Texts(segments));
        Assert.AreEqual(DefaultColor, segments[0].Color);
        Assert.AreEqual(MentionColor, segments[1].Color);
        Assert.AreEqual(DefaultColor, segments[2].Color);
    }

    [TestMethod]
    public void LoneAt_IsIgnored()
    {
        ImmutableArray<ChatTextSegment> segments = Split("hi @ there", null, out bool mentionsSelf, "bob");

        Assert.IsFalse(mentionsSelf);
        CollectionAssert.AreEqual(new[] { "hi @ there" }, Texts(segments));
        Assert.AreEqual(DefaultColor, segments[0].Color);
    }

    [TestMethod]
    public void UnmatchedMention_PreservesWholeTextUncolored()
    {
        ImmutableArray<ChatTextSegment> segments = Split("hi @nobody there", null, out bool mentionsSelf, "bob");

        Assert.IsFalse(mentionsSelf);
        CollectionAssert.AreEqual(new[] { "hi @nobody there" }, Texts(segments));
        Assert.AreEqual(DefaultColor, segments[0].Color);
    }

    [TestMethod]
    public void InnerAt_DoesNotFallThroughToAShorterName()
    {
        ImmutableArray<ChatTextSegment> segments = Split("hi @a@b", null, out bool mentionsSelf, "b");

        Assert.IsFalse(mentionsSelf);
        CollectionAssert.AreEqual(new[] { "hi @a@b" }, Texts(segments));
        Assert.AreEqual(DefaultColor, segments[0].Color);
    }

    [TestMethod]
    public void MentionNameMayContainAtSign()
    {
        ImmutableArray<ChatTextSegment> segments = Split("hi @a@b there", "a@b", out bool mentionsSelf, "a@b");

        Assert.IsTrue(mentionsSelf);
        CollectionAssert.AreEqual(new[] { "hi ", "@a@b", " there" }, Texts(segments));
        Assert.AreEqual(MentionColor, segments[1].Color);
    }

    [TestMethod]
    public void MultipleMentions_AreAllColored_AndSelfIsReported()
    {
        ImmutableArray<ChatTextSegment> segments
            = Split("@bob @alice", "alice", out bool mentionsSelf, "bob", "alice");

        Assert.IsTrue(mentionsSelf);
        CollectionAssert.AreEqual(new[] { "@bob", " ", "@alice" }, Texts(segments));
        Assert.AreEqual(MentionColor, segments[0].Color);
        Assert.AreEqual(DefaultColor, segments[1].Color);
        Assert.AreEqual(MentionColor, segments[2].Color);
    }

    [TestMethod]
    public void NoAt_ReturnsSegmentUnchanged()
    {
        ImmutableArray<ChatTextSegment> segments = Split("hello world", null, out bool mentionsSelf, "bob");

        Assert.IsFalse(mentionsSelf);
        CollectionAssert.AreEqual(new[] { "hello world" }, Texts(segments));
        Assert.AreEqual(DefaultColor, segments[0].Color);
    }

    [TestMethod]
    public void NonAsciiWhitespace_DelimitsMention()
    {
        ImmutableArray<ChatTextSegment> segments = Split("hi\u00A0@bob\u00A0there", null, out bool mentionsSelf, "bob");

        Assert.IsFalse(mentionsSelf);
        CollectionAssert.AreEqual(new[] { "hi\u00A0", "@bob", "\u00A0there" }, Texts(segments));
        Assert.AreEqual(MentionColor, segments[1].Color);
    }

    [TestMethod]
    public void NullSelfName_WithMatchingName_StillColored_NotSelf()
    {
        ImmutableArray<ChatTextSegment> segments = Split("@bob", null, out bool mentionsSelf, "bob");

        Assert.IsFalse(mentionsSelf);
        Assert.AreEqual(MentionColor, segments[0].Color);
    }

    [TestMethod]
    public void EmptyNameSet_NoMentions()
    {
        ImmutableArray<ChatTextSegment> segments = Split("@bob hi", "bob", out bool mentionsSelf);

        Assert.IsFalse(mentionsSelf);
        CollectionAssert.AreEqual(new[] { "@bob hi" }, Texts(segments));
        Assert.AreEqual(DefaultColor, segments[0].Color);
    }
}
