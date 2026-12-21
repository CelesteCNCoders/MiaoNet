using MiaoNet.Shared;

namespace MiaoNet.ClientShared;

public interface IModPlayer
{
    int ID { get; }

    PlayerInfo Info { get; }

    PlayerLocation Location { get; }
    
    PlayerGlobalFlags GlobalFlags { get; }
}

