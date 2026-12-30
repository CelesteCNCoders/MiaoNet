using Microsoft.Xna.Framework.Input;
using MouseButton = Monocle.MInput.MouseData.MouseButtons;

// The unit test project runs without FNA or Everest.
namespace Microsoft.Xna.Framework.Input
{
    internal enum Keys { None, D1, D2, D3 }
}

namespace Monocle.MInput.MouseData
{
    internal enum MouseButtons { Left, Right }
}

namespace Celeste.Mod.MiaoNet
{
    internal sealed class EmoteSettings
    {
        public string Content { get; set; } = string.Empty;
        public Keys Key { get; set; }
        public MouseButton? Mouse { get; set; }
    }
}
