using Microsoft.Xna.Framework.Input;
using MouseButton = Monocle.MInput.MouseData.MouseButtons;

namespace Celeste.Mod.MiaoNet;

internal sealed class EmoteHotkey(Keys key = Keys.None, MouseButton? mouse = null)
{
    public event Action? Changed;

    public Keys Key { get; private set; } = mouse.HasValue ? Keys.None : key;
    public MouseButton? Mouse { get; private set; } = mouse;

    public void Toggle(Keys key)
    {
        if (key == Keys.None)
            return;
        Key = Key == key ? Keys.None : key;
        Mouse = null;
        Changed?.Invoke();
    }

    public void Toggle(MouseButton button)
    {
        Mouse = Mouse == button ? null : button;
        Key = Keys.None;
        Changed?.Invoke();
    }
}
