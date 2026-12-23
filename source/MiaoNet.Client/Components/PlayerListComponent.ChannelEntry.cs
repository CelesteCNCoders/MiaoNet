using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace Celeste.Mod.MiaoNet;

public sealed partial class PlayerListComponent
{
    internal sealed class PlayerListChannelEntry
    {
        public readonly OnlineChannel Channel;
        public readonly List<PlayerListEntry> Players;
        public string Header;

        public PlayerListChannelEntry(OnlineChannel channel, List<PlayerListEntry> players)
        {
            Channel = channel;
            Players = players;
            Update();
        }

        [MemberNotNull(nameof(Header))]
        public void Update()
        {
            Header = PFormat.Format(
                CultureInfo.CurrentCulture,
                Dialog.Get("miaonet_player_list_channel_header"),
                Channel.Info.Name,
                Players.Count
            );
        }
        
        public float HeaderWidth;

        public void Measure(float scale)
            => HeaderWidth = MiaoNetFont.Measure(Header).X * scale;
    }
}
