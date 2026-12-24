using System.Globalization;

namespace Celeste.Mod.MiaoNet;

public static class MiaoNetCommands
{
    [Command("con", "Connect to MiaoNet.")]
    public static void Connect(string? server = null, string? port = null)
    {
        var ctx = MiaoNetModule.Instance.MiaoNetContext;

        string targetHost = server ?? ctx.TargetServer;
        int targetPort = port is null ? ctx.TargetPort : int.Parse(port, CultureInfo.InvariantCulture);
        ctx.TargetServer = targetHost;
        ctx.TargetPort = targetPort;
        ctx.Connect();
    }

    [Command("dc", "Disconnect from MiaoNet.")]
    public static void Disconnect()
    {
        MiaoNetModule.Instance.MiaoNetContext.Disconnect();
    }

#if !USE_CELEMIAO_AUTH
    [Command("mn_avatar", "Set the avatar of miaonet")]
    public static void SetAvatar(string? url)
    {
        MiaoNetModule.Settings.AvatarUrl = url;
    }
#endif

#if DEBUG
    [Command("mn_status", "Show a MiaoNet status message.")]
    public static void ShowStatus(string text, bool spin = false)
    {
        var ctx = MiaoNetModule.Instance.MiaoNetContext;
        ctx.StatusComponent.ShowStatusMessage(text, spin);
    }
#endif

    [Command("mn_oobe", "Goto oobe.")]
    public static void OpenOobe()
    {
        if (Engine.Scene is Overworld overworld)
        {
            overworld.ReloadMenus(Overworld.StartMode.ReturnFromOptions);
            overworld.Goto<OuiMiaoNetOobe>();
        }
    }
}
