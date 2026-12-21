using Microsoft.Extensions.Logging;

namespace MiaoNet.Server;

public static class AppEvents
{
    public static readonly EventId Connection = new(10, "Connection");
    public static readonly EventId Game = new(11, "Game");
    public static readonly EventId Channel = new(12, "Channel");
    public static readonly EventId Chat = new(13, "Chat");
    public static readonly EventId Command = new(14, "Command");
    public static readonly EventId GameState = new(15, "GameState");
    public static readonly EventId GameChat = new(16, "GameChat");
    public static readonly EventId Server = new(17, "Server");
    public static readonly EventId Certificate = new(18, "Certificate");
    public static readonly EventId Http = new(19, "Http");
    public static readonly EventId Auth = new(20, "Auth");
    public static readonly EventId NetMod = new(21, "NetMod");
}
