namespace MiaoNet.ClientShared;

internal interface IModPlayerDirectory
{
    IModPlayer Self { get; }

    IReadOnlyCollection<IModPlayer> Players { get; }
    
    IModPlayer? FindPlayer(int id);
}
