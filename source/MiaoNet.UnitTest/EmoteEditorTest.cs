using Celeste.Mod.MiaoNet;
using MiaoNet.Shared;

namespace MiaoNet.UnitTest;

[TestClass]
public sealed class EmoteEditorTest
{
    [TestMethod]
    public void Roster_WrapsBetweenAddRowAndLastEmote()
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
        var draft = EmoteEditorDraft.Load("g12:hero/ run idle run !");
        var folder = new EmoteAtlasFolder(["hero/run01", "hero/run00", "hero/run03"], "hero/");
        var group = folder.Groups["hero/run"];
        Assert.IsTrue(draft.CanSplit(0, group));
        draft.Split(0, group);
        CollectionAssert.AreEqual(new[] { "hero/run00", "hero/run01", "hero/idle", "hero/run" }, draft.Frames);
        Assert.AreEqual(12, draft.Fps);
        Assert.IsFalse(draft.Loop);
    }

    [TestMethod]
    public void Split_RespectsEntryAndSuffixLimits()
    {
        var draft = EmoteEditorDraft.Load("g:run");
        draft.Frames.AddRange(Enumerable.Repeat("other", 253));
        Assert.IsTrue(draft.CanSplit(0, ["run0", "run1"]));
        Assert.IsFalse(draft.CanSplit(0, ["run0", "run1", "run2"]));
        string stem = new('r', 255);
        draft.Frames[0] = stem;
        Assert.IsFalse(draft.CanSplit(0, [stem + "0", stem + "1"]));
    }

    [TestMethod]
    public void Draft_ExpandsPrefixWithoutLosingRepeatedFramesOrPlaybackOptions()
    {
        var draft = EmoteEditorDraft.Load("p0:theo/yolo0 3 2 3 !");
        Assert.AreEqual(EmoteAtlasCategory.Portrait, draft.Category);
        Assert.IsFalse(draft.Loop);
        Assert.AreEqual(0, draft.Fps);
        CollectionAssert.AreEqual(new[] { "theo/yolo03", "theo/yolo02", "theo/yolo03" }, draft.Frames);
    }

    [TestMethod]
    public void ToEmoteData_PreservesEditedFrameOrderAndPlaybackSettings()
    {
        var draft = EmoteEditorDraft.Load("p12:theo/yolo0 3 2 !");
        draft.Frames.Reverse();
        var emote = draft.ToEmoteData();
        draft.Frames.Clear();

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
        var draft = EmoteEditorDraft.Load($"g:{prefix} 01 02");
        Assert.IsTrue(draft.CanAppend(prefix + "03"));
        Assert.IsFalse(draft.CanAppend("other"));
        var emote = draft.ToEmoteData();
        Assert.AreEqual(prefix + "01", emote.Prefix + emote.Frames[0]);
    }

    [TestMethod]
    public void Draft_PreservesSingleGroupAndDoesNotReinterpretTypedText()
    {
        var sprite = EmoteEditorDraft.Load("i:heart/spin");
        CollectionAssert.AreEqual(new[] { "heart/spin" }, sprite.Frames);
        var text = EmoteEditorDraft.Load("Hi!");
        text.Text = "i:heart/spin";
        Assert.IsFalse(text.IsSprite);
    }
}
