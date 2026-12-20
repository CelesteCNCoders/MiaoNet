namespace Celeste.Mod.MiaoNet;

internal enum OobeStep
{
    Welcome,
    Login,
    Connect,
    PlayerList,
    Chat,
    Commands,
    Players,
    EmoteShortcut,
    EmoteCommand,
    EmoteEditor,
    Teleport,
    Watch,
    Mention,
    Interactions,
    Channel,
    ChannelPrivate,
    ChatScopes,
    PhotoMode,
    Fireworks,
    Alchemy,
    LiveMode,
    Interface,
    Finish,
}

internal static class OobeStepCatalog
{
    internal static OobeStep Previous(OobeStep step) => (OobeStep)((int)step - 1);

    internal static OobeStep Next(OobeStep step) => (OobeStep)((int)step + 1);
}
