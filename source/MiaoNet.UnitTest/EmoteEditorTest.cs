using Celeste.Mod.MiaoNet;
using MiaoNet.Shared;

namespace MiaoNet.UnitTest;

[TestClass]
public sealed class EmoteEditorTest
{
    [TestMethod]
    public void EmoteList_WrapsBetweenAddRowAndLastEmote()
    {
        Assert.AreEqual(24, EditorNavigation.Move(0, 25, 9, EditorCommand.Up, wrap: true));
        Assert.AreEqual(0, EditorNavigation.Move(24, 25, 9, EditorCommand.Down, wrap: true));
        Assert.AreEqual(0, EditorNavigation.Move(0, 1, 9, EditorCommand.Down, wrap: true));
    }

    [TestMethod]
    public void Grid_StopsAtEdgesAndReachesPartialLastRow()
    {
        Assert.AreEqual(4, EditorNavigation.Move(4, 12, 4, EditorCommand.Right, 5));
        Assert.AreEqual(5, EditorNavigation.Move(5, 12, 4, EditorCommand.Left, 5));
        Assert.AreEqual(11, EditorNavigation.Move(9, 12, 4, EditorCommand.Down, 5));
        Assert.AreEqual(10, EditorNavigation.Move(10, 12, 4, EditorCommand.Down, 5));
    }

    [TestMethod]
    public void Grid_PagingKeepsFocusVisibleWithoutScrollingInsideViewport()
    {
        int next = EditorNavigation.Move(3, 42, 4, EditorCommand.PageDown, 5);
        Assert.AreEqual(23, next);
        Assert.AreEqual(1, EditorNavigation.Reveal(0, next / 5, 4));
        Assert.AreEqual(1, EditorNavigation.Reveal(1, 2, 4));
        Assert.AreEqual(0, EditorNavigation.Reveal(1, 0, 4));
        Assert.AreEqual(41, EditorNavigation.Move(next, 42, 4, EditorCommand.PageDown, 5));
    }

    [TestMethod]
    public void Folder_GroupsContiguousFramesAndKeepsFilesAfterGap()
    {
        var folder = new EmoteAtlasFolder(["other/run00", "hero/sad01", "hero/sad00", "hero/sad03", "hero/idle/blink"], "hero/");
        CollectionAssert.AreEqual(new[] { "hero/idle/" }, folder.Folders);
        CollectionAssert.AreEqual(new[] { "hero/sad", "hero/sad03" }, folder.Entries);
        CollectionAssert.AreEqual(new[] { "hero/sad00", "hero/sad01" }, folder.Groups["hero/sad"]);
    }

    [TestMethod]
    public void Folder_PrefersExactKeyAndShortestNumberedSuffix()
    {
        var folder = new EmoteAtlasFolder(["wave", "wave00", "wave01", "wave1", "wave002"], "");
        CollectionAssert.AreEqual(new[] { "wave", "wave1", "wave002" }, folder.Groups["wave"]);
        CollectionAssert.AreEqual(new[] { "wave", "wave00", "wave01" }, folder.Entries);
    }

    [TestMethod]
    public void Split_ReplacesOnlySelectedGroupWithFullKeysInPlaybackOrder()
    {
        var draft = EmoteDraft.Load("g12:hero/ run idle run !");
        var folder = new EmoteAtlasFolder(["hero/run01", "hero/run00", "hero/run03"], "hero/");
        var group = folder.Groups["hero/run"];
        Assert.IsTrue(draft.CanSplit(0, group));
        draft.Split(0, group);
        CollectionAssert.AreEqual(new[] { "hero/run00", "hero/run01", "hero/idle", "hero/run" }, draft.Frames.ToArray());
        Assert.AreEqual(12, draft.Fps);
        Assert.IsFalse(draft.Loop);
    }

    [TestMethod]
    public void Split_RespectsEntryAndSuffixLimits()
    {
        var draft = EmoteDraft.Load("g:run");
        for (int i = 0; i < 253; i++)
            draft.AppendFrame("other");
        Assert.IsTrue(draft.CanSplit(0, ["run0", "run1"]));
        Assert.IsFalse(draft.CanSplit(0, ["run0", "run1", "run2"]));
        string stem = new('r', 255);
        draft = EmoteDraft.Load($"g:{stem}");
        draft.AppendFrame("other");
        Assert.IsFalse(draft.CanSplit(0, [stem + "0", stem + "1"]));
    }

    [TestMethod]
    public void ChangeCategory_DropsFramesOnlyWhenChangingAtlas()
    {
        var draft = EmoteDraft.Load("g12:hero/ run idle !");
        draft.ChangeCategory(EmoteAtlasCategory.Gameplay);
        Assert.HasCount(2, draft.Frames);

        draft.ChangeCategory(EmoteAtlasCategory.Portrait);
        Assert.AreEqual(EmoteAtlasCategory.Portrait, draft.Category);
        Assert.IsEmpty(draft.Frames);
        Assert.AreEqual(12, draft.Fps);
        Assert.IsFalse(draft.Loop);
    }

    [TestMethod]
    public void FrameLimit_AllowsAddingAgainAfterRemovingAFrame()
    {
        var draft = new EmoteDraft(true);
        for (int i = 0; i < byte.MaxValue; i++)
            draft.AppendFrame("frame");
        Assert.IsTrue(draft.IsAtFrameLimit);
        draft.RemoveFrame(0);
        Assert.IsFalse(draft.IsAtFrameLimit);
    }

    [TestMethod]
    public void Draft_NotifiesOnlyWhenTextOrPlaybackSettingsChange()
    {
        var text = EmoteDraft.Load("Hi");
        var animation = EmoteDraft.Load("g12:run !");
        List<string> texts = [];
        List<(int Fps, bool Loop)> settings = [];
        text.Changed += () => texts.Add(text.Text);
        animation.Changed += () => settings.Add((animation.Fps, animation.Loop));

        text.Text = "Hi";
        text.Text = "Hello";
        animation.Fps = 12;
        animation.Fps = 24;
        animation.Loop = false;
        animation.Loop = true;

        CollectionAssert.AreEqual(new[] { "Hello" }, texts);
        CollectionAssert.AreEqual(new[] { (24, false), (24, true) }, settings);
    }

    [TestMethod]
    public void Draft_NotifiesOnceAfterEachFrameEditIsComplete()
    {
        var draft = EmoteDraft.Load("g:run");
        List<(EmoteAtlasCategory, string)> changes = [];
        draft.Changed += () => changes.Add((draft.Category, string.Join(" ", draft.Frames)));

        draft.AppendFrame("idle");
        draft.SwapFrames(0, 1);
        draft.Split(1, ["run0", "run1"]);
        draft.RemoveFrame(0);
        draft.ChangeCategory(EmoteAtlasCategory.Gameplay);
        draft.ChangeCategory(EmoteAtlasCategory.Portrait);

        CollectionAssert.AreEqual(new[]
        {
            (EmoteAtlasCategory.Gameplay, "run idle"),
            (EmoteAtlasCategory.Gameplay, "idle run"),
            (EmoteAtlasCategory.Gameplay, "idle run0 run1"),
            (EmoteAtlasCategory.Gameplay, "run0 run1"),
            (EmoteAtlasCategory.Portrait, "")
        }, changes);
    }

    [TestMethod]
    public void Draft_ExpandsPrefixWithoutLosingRepeatedFramesOrPlaybackOptions()
    {
        var draft = EmoteDraft.Load("p0:theo/yolo0 3 2 3 !");
        Assert.AreEqual(EmoteAtlasCategory.Portrait, draft.Category);
        Assert.IsFalse(draft.Loop);
        Assert.AreEqual(0, draft.Fps);
        CollectionAssert.AreEqual(new[] { "theo/yolo03", "theo/yolo02", "theo/yolo03" }, draft.Frames.ToArray());
    }

    [TestMethod]
    public void ToEmoteData_PreservesEditedFrameOrderAndPlaybackSettings()
    {
        var draft = EmoteDraft.Load("p12:theo/yolo0 3 2 !");
        draft.SwapFrames(0, 1);
        var emote = draft.ToEmoteData();
        draft.RemoveFrame(0);

        Assert.AreEqual(EmoteAtlasCategory.Portrait, emote.Category);
        Assert.AreEqual((ushort)12, emote.Fps);
        Assert.IsFalse(emote.Loop);
        CollectionAssert.AreEqual(new[] { "theo/yolo02", "theo/yolo03" },
            emote.Frames.Select(frame => emote.Prefix + frame).ToArray());
    }

    [TestMethod]
    public void Draft_LongAtlasKeysRequireASharedPrefix()
    {
        string prefix = new('a', 255);
        var draft = EmoteDraft.Load($"g:{prefix} 01 02");
        Assert.IsTrue(draft.CanAppend(prefix + "03"));
        Assert.IsFalse(draft.CanAppend("other"));
        var emote = draft.ToEmoteData();
        Assert.AreEqual(prefix + "01", emote.Prefix + emote.Frames[0]);
    }

    [TestMethod]
    public void Editor_PreservesTextAndAnimationWithTheSameContentAcrossSaves()
    {
        var model = new EmoteEditorModel([new() { Content = "i:heart/spin" }]);
        model.Add(sprite: false);
        model.CurrentDraft!.Text = "i:heart/spin";

        var saved = model.PrepareSave().Entries;
        Assert.AreEqual("i:heart/spin", saved[0].Content);
        Assert.AreEqual(@"\i:heart/spin", saved[1].Content);

        var reopened = new EmoteEditorModel(saved);
        CollectionAssert.AreEqual(new[] { "heart/spin" }, reopened.Entries[0].Draft.Frames.ToArray());
        Assert.IsFalse(reopened.Entries[1].Draft.IsSprite);
        Assert.AreEqual("i:heart/spin", reopened.Entries[1].Draft.Text);
        Assert.AreEqual(saved[1].Content, reopened.PrepareSave().Entries[1].Content);
    }

    [TestMethod]
    public void Draft_ReportsEmptyTextAndAnimations()
    {
        var emptyText = new EmoteDraft(false) { Text = " \t" };
        Assert.IsTrue(emptyText.IsEmpty);
        Assert.IsTrue(emptyText.TryEncode(out string emptyContent));
        Assert.AreEqual(" \t", emptyContent);

        var animation = new EmoteDraft(true);
        Assert.IsTrue(animation.IsEmpty);
        animation.AppendFrame("frame");
        Assert.IsFalse(animation.IsEmpty);
    }

    [TestMethod]
    [DataRow(@"\\i:heart/spin", @"\i:heart/spin")]
    [DataRow(@"a\\b\\", @"a\b\")]
    [DataRow(@"\I: hello", "I: hello")]
    [DataRow(@"\i:heart/spin ! ", "i:heart/spin ! ")]
    public void Draft_RoundTripsLiteralText(string encoded, string text)
    {
        var draft = EmoteDraft.Load(encoded);
        Assert.IsFalse(draft.IsSprite);
        Assert.AreEqual(text, draft.Text);
        Assert.IsTrue(draft.TryEncode(out string saved));
        Assert.AreEqual(encoded, saved);
    }

    [TestMethod]
    public void Draft_LoadsExcessiveFrameListAsLiteralText()
    {
        string content = "p: " + string.Join(' ', Enumerable.Repeat("x", 1000));
        var draft = EmoteDraft.Load(content);
        Assert.IsFalse(draft.IsSprite);
        Assert.AreEqual(content, draft.Text);
    }

    [TestMethod]
    public void Draft_EncodesAnimationsWithoutLosingFramesOrSettings()
    {
        var draft = new EmoteDraft(true)
        {
            Fps = 12,
            Loop = false
        };
        draft.ChangeCategory(EmoteAtlasCategory.Gameplay);
        draft.AppendFrame("hero/run00");
        draft.AppendFrame("hero/run01");
        draft.AppendFrame("hero/run00");

        Assert.IsTrue(draft.TryEncode(out string content));
        Assert.IsTrue(EmoteData.TryParse(content, out var parsed));
        Assert.AreEqual(draft.Category, parsed.Category);
        Assert.AreEqual((ushort)draft.Fps, parsed.Fps);
        Assert.AreEqual(draft.Loop, parsed.Loop);
        CollectionAssert.AreEqual(draft.Frames.ToArray(), parsed.Frames.Select(frame => parsed.Prefix + frame).ToArray());
        Assert.IsTrue(parsed.Frames.All(frame => frame.Length > 0));

        var bangSuffixes = new EmoteDraft(true);
        bangSuffixes.AppendFrame("frame!");
        bangSuffixes.AppendFrame("frame!");
        Assert.IsTrue(bangSuffixes.TryEncode(out content));
        Assert.IsTrue(EmoteData.TryParse(content, out parsed));
        CollectionAssert.AreEqual(bangSuffixes.Frames.ToArray(), parsed.Frames.Select(frame => parsed.Prefix + frame).ToArray());

        var single = EmoteDraft.Load("p12:hero/idle !");
        Assert.IsTrue(single.TryEncode(out content));
        Assert.IsTrue(EmoteData.TryParse(content, out parsed));
        Assert.AreEqual("hero/idle", parsed.Prefix + parsed.Frames[0]);
        Assert.IsFalse(parsed.Loop);
    }

    [TestMethod]
    public void Animation_RoundTripsSpacesAndLiteralBackslashesInAtlasKeys()
    {
        var draft = new EmoteDraft(true);
        draft.ChangeCategory(EmoteAtlasCategory.Gameplay);
        const string key = "decals/10-farewell/floating house";
        Assert.IsTrue(draft.CanAppend(key));
        draft.AppendFrame(key);
        Assert.IsTrue(draft.TryEncode(out string content));
        Assert.AreEqual(@"g:decals/10-farewell/floating\ house", content);
        Assert.AreEqual(key, EmoteDraft.Load(content).Frames.Single());

        draft.AppendFrame(@"decals/10-farewell/floating house\1");
        draft.AppendFrame("decals/10-farewell/floating house 2");
        Assert.IsTrue(draft.TryEncode(out content));
        CollectionAssert.AreEqual(draft.Frames.ToArray(), EmoteDraft.Load(content).Frames.ToArray());
    }

    [TestMethod]
    public void Animation_DistinguishesEscapedSpacesFromFrameSeparators()
    {
        var draft = EmoteDraft.Load(@"g:base\\ one\ two three\\\ four !");
        CollectionAssert.AreEqual(new[] { @"base\one two", @"base\three\ four" }, draft.Frames.ToArray());
        Assert.IsFalse(draft.Loop);
        Assert.IsTrue(draft.TryEncode(out string content));
        Assert.AreEqual(@"g:base\\ one\ two three\\\ four !", content);
    }

    [TestMethod]
    public void Draft_RejectsUnrepresentableAnimationPathsAndSuffixes()
    {
        var whitespacePath = new EmoteDraft(true);
        whitespacePath.AppendFrame("two\twords");
        Assert.IsFalse(whitespacePath.TryEncode(out _));

        var ambiguousBang = new EmoteDraft(true);
        ambiguousBang.AppendFrame("frame");
        ambiguousBang.AppendFrame("!");
        Assert.IsFalse(ambiguousBang.TryEncode(out _));

        var longSuffix = new EmoteDraft(true);
        longSuffix.AppendFrame("a");
        string key = new string('b', byte.MaxValue - 1) + " ";
        Assert.IsFalse(longSuffix.CanAppend(key));
        longSuffix.AppendFrame(key);
        Assert.IsFalse(longSuffix.TryEncode(out _));

        var tooManyFrames = new EmoteDraft(true);
        for (int i = 0; i <= byte.MaxValue; i++)
            tooManyFrames.AppendFrame("frame");
        Assert.IsFalse(tooManyFrames.TryEncode(out _));
    }
}
