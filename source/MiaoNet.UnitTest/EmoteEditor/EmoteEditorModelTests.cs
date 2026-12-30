using Celeste.Mod.MiaoNet;
using Microsoft.Xna.Framework.Input;
using MouseButton = Monocle.MInput.MouseData.MouseButtons;

namespace MiaoNet.UnitTest;

[TestClass]
public sealed class EmoteEditorModelTests
{
    [TestMethod]
    public void SelectingAndPreparingSaveDoNotMarkDraftsDirty()
    {
        var model = new EmoteEditorModel([new() { Content = "first" }, new() { Content = "g:run" }]);
        Assert.AreEqual("first", model.CurrentDraft!.Text);
        Assert.IsFalse(model.Select(0));
        Assert.IsTrue(model.Select(1));
        Assert.IsTrue(model.CurrentDraft!.IsSprite);
        Assert.IsFalse(model.IsDirty);
        Assert.IsNull(model.PrepareSave().InvalidIndex);
        Assert.IsFalse(model.IsDirty);
    }

    [TestMethod]
    public void EditingAnUnselectedDraftMarksTheModelDirty()
    {
        var model = new EmoteEditorModel([new() { Content = "g12:hero/ run run idle !" }, new() { Content = "Hi" }]);
        var animation = model.CurrentDraft!;
        model.Select(1);
        animation.SwapFrames(0, 1);
        Assert.IsFalse(model.IsDirty);

        animation.SwapFrames(1, 2);

        Assert.IsTrue(model.IsDirty);
        Assert.AreEqual("Hi", model.CurrentDraft!.Text);
    }

    [TestMethod]
    public void ChangingOnlyTheHotkeyMarksTheModelDirtyWithoutChangingTheDraft()
    {
        var original = new EmoteSettings { Content = "Hi", Key = Keys.D1 };
        var model = new EmoteEditorModel([original]);
        var entry = model.CurrentEntry!;
        int draftChanges = 0;
        entry.Draft.Changed += () => draftChanges++;
        Assert.IsFalse(model.IsDirty);

        entry.Hotkey.Toggle(MouseButton.Left);

        Assert.IsTrue(model.IsDirty);
        Assert.AreEqual(0, draftChanges);
        Assert.AreEqual(Keys.D1, original.Key);
        Assert.IsNull(original.Mouse);
        var saved = model.PrepareSave().Entries.Single();
        Assert.AreEqual(Keys.None, saved.Key);
        Assert.AreEqual(MouseButton.Left, saved.Mouse);
    }

    [TestMethod]
    public void HotkeyNotifiesOnceAfterReplacingOrClearingABinding()
    {
        var hotkey = new EmoteHotkey(mouse: MouseButton.Right);
        List<(Keys, MouseButton?)> changes = [];
        hotkey.Changed += () => changes.Add((hotkey.Key, hotkey.Mouse));

        hotkey.Toggle(Keys.None);
        hotkey.Toggle(Keys.D1);
        hotkey.Toggle(Keys.D1);
        hotkey.Toggle(Keys.D2);
        hotkey.Toggle(MouseButton.Left);
        hotkey.Toggle(MouseButton.Left);

        CollectionAssert.AreEqual(new (Keys, MouseButton?)[]
        {
            (Keys.D1, null),
            (Keys.None, null),
            (Keys.D2, null),
            (Keys.None, MouseButton.Left),
            (Keys.None, null)
        }, changes);
    }

    [TestMethod]
    public void AddingToAnEmptyListSelectsTheNewDraft()
    {
        var model = new EmoteEditorModel([]);
        Assert.IsNull(model.CurrentEntry);
        model.DeleteCurrent();
        Assert.IsFalse(model.IsDirty);

        model.Add(sprite: false);
        Assert.IsTrue(model.IsDirty);
        Assert.IsFalse(model.CurrentDraft!.IsSprite);
        model.Add(sprite: true);
        Assert.AreEqual(1, model.SelectedIndex);
        Assert.IsTrue(model.CurrentDraft!.IsSprite);
    }

    [TestMethod]
    public void DeleteSelectsTheNextDraftOrThePreviousOneAtTheEnd()
    {
        var model = new EmoteEditorModel([
            new() { Content = "first" }, new() { Content = "middle" }, new() { Content = "last", Key = Keys.D3 }
        ]);
        model.Select(1);
        model.DeleteCurrent();
        Assert.IsTrue(model.IsDirty);
        Assert.AreEqual(1, model.SelectedIndex);
        Assert.AreEqual("last", model.CurrentDraft!.Text);
        Assert.AreEqual(Keys.D3, model.CurrentEntry!.Hotkey.Key);

        model.DeleteCurrent();
        Assert.AreEqual("first", model.CurrentDraft!.Text);
        model.DeleteCurrent();
        Assert.IsNull(model.CurrentDraft);
        Assert.AreEqual(-1, model.SelectedIndex);
        Assert.IsEmpty(model.PrepareSave().Entries);
    }

    [TestMethod]
    public void SaveSkipsEmptyDraftsAndKeepsHotkeysWithTheirContent()
    {
        var model = new EmoteEditorModel([
            new() { Content = "Hi!", Key = Keys.D1 }, new() { Content = " " }, new() { Content = "g:run", Mouse = MouseButton.Right }
        ]);
        model.Add(sprite: true);
        var result = model.PrepareSave();
        Assert.IsNull(result.InvalidIndex);
        Assert.AreEqual(2, result.EmptyCount);
        Assert.HasCount(2, result.Entries);
        Assert.AreEqual("Hi!", result.Entries[0].Content);
        Assert.AreEqual(Keys.D1, result.Entries[0].Key);
        Assert.AreEqual("g:run", result.Entries[1].Content);
        Assert.AreEqual(MouseButton.Right, result.Entries[1].Mouse);
    }

    [TestMethod]
    public void EditingAndPreparingSaveLeaveTheOriginalSettingsAndPreviousSnapshotsUntouched()
    {
        var original = new EmoteSettings { Content = "before", Key = Keys.D1 };
        var model = new EmoteEditorModel([original]);
        model.CurrentDraft!.Text = "edited";
        Assert.IsTrue(model.IsDirty);
        model.CurrentEntry!.Hotkey.Toggle(Keys.D2);
        var saved = model.PrepareSave().Entries.Single();
        model.CurrentDraft.Text = "changed again";
        model.CurrentEntry.Hotkey.Toggle(Keys.D3);
        Assert.AreEqual("before", original.Content);
        Assert.AreEqual(Keys.D1, original.Key);
        Assert.AreEqual("edited", saved.Content);
        Assert.AreEqual(Keys.D2, saved.Key);
    }

    [TestMethod]
    public void InvalidDraftReportsItsOriginalIndexWithoutReturningAPartialSave()
    {
        var model = new EmoteEditorModel([new() { Content = "valid" }, new() { Content = "" }]);
        model.Add(sprite: true);
        model.CurrentDraft!.AppendFrame("two\twords");
        var result = model.PrepareSave();
        Assert.AreEqual(2, result.InvalidIndex);
        Assert.IsEmpty(result.Entries);

        model.CurrentDraft.RemoveFrame(0);
        model.CurrentDraft.AppendFrame("idle");
        var retry = model.PrepareSave();
        Assert.IsNull(retry.InvalidIndex);
        Assert.AreEqual(1, retry.EmptyCount);
        Assert.HasCount(2, retry.Entries);
    }
}
