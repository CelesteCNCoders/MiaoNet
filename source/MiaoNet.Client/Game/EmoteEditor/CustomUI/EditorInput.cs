using Celeste.Mod.Core;
using Microsoft.Xna.Framework.Input;

namespace Celeste.Mod.MiaoNet;

internal sealed class EditorInput(bool useMouse)
{
    public bool UseMenuNavigation { get; } = !useMouse;

    public EditorCommand Read(bool typing)
    {
        if (!UseMenuNavigation)
        {
            if (MInput.Mouse.PressedRightButton)
                return EditorCommand.Cancel;
            return MInput.Mouse.PressedLeftButton ? EditorCommand.Confirm : EditorCommand.None;
        }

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

    public EditorControl? ResolveTarget(EditorControl root, EditorControl? navigationTarget)
        => UseMenuNavigation ? navigationTarget : root.HitTest(MousePoint());

    public void Dispatch(EditorControl root, EditorControl? navigationTarget, EditorCommand command)
    {
        if (!UseMenuNavigation)
        {
            int wheel = Math.Sign(MInput.Mouse.WheelDelta);
            if (wheel != 0)
                root.HitTest(MousePoint(), wheel: true)?.Scroll?.Invoke(wheel);
        }
        if (command == EditorCommand.Confirm && ResolveTarget(root, navigationTarget) is { Visible: true, Enabled: true } target)
            target.Activate?.Invoke();
    }

    private static Point MousePoint()
    {
        Vector2 position = MInput.Mouse.Position;
        return new((int)position.X, (int)position.Y);
    }
}
