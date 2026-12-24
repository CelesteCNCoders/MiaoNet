using Celeste.Mod.Core;
using Microsoft.Xna.Framework.Input;

namespace Celeste.Mod.MiaoNet;

internal static class EditorInput
{
    public static EditorCommand Read(bool typing)
    {
        var keyboard = MInput.Keyboard;
        if (keyboard.Pressed(Keys.Tab))
            return keyboard.Check(Keys.LeftShift) || keyboard.Check(Keys.RightShift) ? EditorCommand.Previous : EditorCommand.Next;
        if (Input.ESC.Pressed || (!typing || MInput.ControllerHasFocus) && Input.MenuCancel.Pressed)
        {
            Input.ESC.ConsumePress();
            Input.MenuCancel.ConsumePress();
            return EditorCommand.Cancel;
        }
        if (typing)
            return keyboard.Pressed(Keys.Enter) ? EditorCommand.Cancel : EditorCommand.None;
        if (Input.MenuConfirm.Pressed)
        {
            Input.MenuConfirm.ConsumePress();
            return EditorCommand.Confirm;
        }
        if (keyboard.Pressed(Keys.Home)) return EditorCommand.First;
        if (keyboard.Pressed(Keys.End)) return EditorCommand.Last;
        if (keyboard.Pressed(Keys.PageUp) || CoreModule.Settings.MenuPageUp.Pressed) return EditorCommand.PageUp;
        if (keyboard.Pressed(Keys.PageDown) || CoreModule.Settings.MenuPageDown.Pressed) return EditorCommand.PageDown;
        if (Input.MenuUp.Pressed) return EditorCommand.Up;
        if (Input.MenuDown.Pressed) return EditorCommand.Down;
        if (Input.MenuLeft.Pressed) return EditorCommand.Left;
        if (Input.MenuRight.Pressed) return EditorCommand.Right;
        if (keyboard.Pressed(Keys.P) || Input.MenuJournal.Pressed) return EditorCommand.Play;
        return EditorCommand.None;
    }
}
