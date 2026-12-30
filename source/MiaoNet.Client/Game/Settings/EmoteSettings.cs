using Microsoft.Xna.Framework.Input;
using YamlDotNet.Serialization;
using MouseButton = Monocle.MInput.MouseData.MouseButtons;

namespace Celeste.Mod.MiaoNet;

public sealed class EmoteSettings
{
    public string Content
    {
        get => field ?? string.Empty;
        set;
    }

    public Keys Key
    {
        get => Button.Keys.FirstOrDefault();
        set
        {
            Button.Keys.Clear();
            if (value != Keys.None)
            {
                Button.MouseButtons.Clear();
                Button.Keys.Add(value);
            }
        }
    }

    public MouseButton? Mouse
    {
        get => Button.MouseButtons.Count == 0 ? null : Button.MouseButtons[0];
        set
        {
            Button.MouseButtons.Clear();
            if (value.HasValue)
            {
                Button.Keys.Clear();
                Button.MouseButtons.Add(value.Value);
            }
        }
    }

    [YamlIgnore]
    public ButtonBinding Button { get; } = new();

    internal static EmoteSettings FromLegacy(string content, ButtonBinding? binding)
    {
        var result = new EmoteSettings { Content = EmoteCodec.FromLegacy(content) };
        if (binding is not null)
        {
            result.Key = binding.Keys.FirstOrDefault(key => key != Keys.None);
            if (result.Key == Keys.None && binding.MouseButtons.Count > 0)
                result.Mouse = binding.MouseButtons[0];
        }
        return result;
    }
}
