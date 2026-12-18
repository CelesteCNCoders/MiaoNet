using MiaoNet.Shared;

namespace Celeste.Mod.MiaoNet;

internal static class Dialog
{
    public static string Get(string key) => key;
}

internal static class Logger
{
    public static void Debug(string tag, string message) { }
    public static void Info(string tag, string message) { }
    public static void Warn(string tag, string message) { }
}

internal sealed class ClientRequestHandler
{
    public void HandlePacket(ClientState state, PacketEnvelope envelope, PacketBeTeleportedRequest request)
        => throw new NotSupportedException();

    public void HandlePacket(ClientState state, PacketEnvelope envelope, PacketModInfoRequest request)
        => throw new NotSupportedException();
}
