namespace Celeste.Mod.MiaoNet;

// The editor model only copies bindings. The client uses Everest and FNA for the actual buttons.
internal sealed class EmoteSettings
{
    public string Content { get; set; } = string.Empty;
    public int Key { get; set; }
    public int? Mouse { get; set; }
}
