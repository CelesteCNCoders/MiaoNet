using Microsoft.Xna.Framework.Input;
using MouseButton = Monocle.MInput.MouseData.MouseButtons;

namespace Celeste.Mod.MiaoNet;

internal sealed class EditorBindingOverlay : EditorControl
{
    private static readonly MouseButton[] Buttons = Enum.GetValues<MouseButton>();
    private readonly EmoteSettings entry;
    private const float Timeout = 5f;
    private float remaining = Timeout;

    public event Action? BindingChanged;

    public EditorBindingOverlay(EmoteSettings entry)
    {
        this.entry = entry;
    }

    public bool Update()
    {
        remaining -= Engine.RawDeltaTime;
        bool cancelled = MInput.Keyboard.Pressed(Keys.Escape) || remaining <= 0f;
        if (!cancelled && !TryCapture())
            return false;

        Input.ESC.ConsumePress();
        Input.MenuCancel.ConsumePress();
        Input.MenuConfirm.ConsumePress();
        return true;
    }

    private bool TryCapture()
    {
        foreach (var key in MInput.Keyboard.CurrentState.GetPressedKeys())
        {
            if (!MInput.Keyboard.Pressed(key))
                continue;
            entry.Key = entry.Key == key ? Keys.None : key;
            BindingChanged?.Invoke();
            return true;
        }
        foreach (var button in Buttons)
        {
            if (!MInput.Mouse.Pressed(button))
                continue;
            entry.Mouse = entry.Mouse == button ? null : button;
            BindingChanged?.Invoke();
            return true;
        }
        return false;
    }

    protected override void DrawContent(EditorRenderer renderer, Rectangle area)
    {
        Draw.Rect(-1f, -1f, Engine.Width + 2, Engine.Height + 2, Color.Black * (0.9f * Math.Min(1f, (Timeout - remaining) * 8f)));
        ActiveFont.DrawEdgeOutline(EditorStrings.Local("bind"), renderer.At(EditorLayout.CenterX, ConfirmationLayout.TitleY),
            new Vector2(0.5f), Vector2.One * ConfirmationLayout.TitleScale, Color.Gray, 4f, Color.DarkSlateBlue, 2f, Color.Black);
    }
}
