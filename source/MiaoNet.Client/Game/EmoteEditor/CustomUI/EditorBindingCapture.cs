using Microsoft.Xna.Framework.Input;
using MouseButton = Monocle.MInput.MouseData.MouseButtons;

namespace Celeste.Mod.MiaoNet;

internal sealed class EditorBindingCapture : EditorControl
{
    private static readonly MouseButton[] Buttons = Enum.GetValues<MouseButton>();
    private readonly EmoteSettings entry;
    private readonly Action changed;
    private const float Timeout = 5f;
    private float remaining = Timeout;

    public EditorBindingCapture(EmoteSettings entry, Action changed)
    {
        this.entry = entry;
        this.changed = changed;
    }

    public bool Update()
    {
        remaining -= Engine.RawDeltaTime;
        if (MInput.Keyboard.Pressed(Keys.Escape) || remaining <= 0f)
            return true;
        foreach (var key in MInput.Keyboard.CurrentState.GetPressedKeys())
        {
            if (!MInput.Keyboard.Pressed(key))
                continue;
            entry.Key = entry.Key == key ? Keys.None : key;
            changed();
            return true;
        }
        foreach (var button in Buttons)
        {
            if (!MInput.Mouse.Pressed(button))
                continue;
            entry.Mouse = entry.Mouse == button ? null : button;
            changed();
            return true;
        }
        return false;
    }

    protected override void DrawContent(EditorUI ui, Rectangle area)
    {
        Draw.Rect(0, 0, Engine.Width, Engine.Height, Color.Black * (0.9f * Math.Min(1f, (Timeout - remaining) * 8f)));
        ActiveFont.DrawEdgeOutline(EditorUI.Local("bind"), ui.At(EditorLayout.CenterX, ConfirmationLayout.TitleY),
            new Vector2(0.5f), Vector2.One * ConfirmationLayout.TitleScale, Color.Gray, 4f, Color.DarkSlateBlue, 2f, Color.Black);
        ui.Label(ConfirmationLayout.Option(0), MathF.Ceiling(remaining).ToString(System.Globalization.CultureInfo.InvariantCulture), 1f);
        ui.Label(ConfirmationLayout.CaptureHelp, EditorUI.Local("bind_help"));
    }
}
