namespace MiaoNet.Server;

public sealed record ServerConnectionOptions(TimeSpan DisconnectTimeout, TimeSpan SendBatchInterval, int SendBatchSize);
