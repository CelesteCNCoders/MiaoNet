using MiaoNet.Shared;

namespace MiaoNet.ClientShared;

public sealed record ConnectionEndInfo(ConnectionEndKind Kind, string? Message, Exception? Error)
{
    public DisconnectReason? RemoteReason { get; init; }

    public override string ToString()
        => Kind switch
        {
            ConnectionEndKind.RemoteDisconnect when Message is not null => $"Remote disconnect: {Message}",
            ConnectionEndKind.Error when Error is not null => $"Connection error: {Error.Message}",
            _ => Kind.ToString(),
        };
}
