using MiaoNet.Shared;

namespace Celeste.Mod.MiaoNet;

/// <summary>
/// Loads remote player avatars off the main thread and registers them on it. The caller
/// supplies a posting delegate bound to the connection state the load belongs to, so a
/// result that arrives after the state was replaced is dropped instead of registering
/// an avatar for a session that is no longer active.
/// </summary>
internal sealed class AvatarLoader
{
    public event Action<OnlinePlayer>? Loaded;

    public void Load(OnlinePlayer player, Action<Action> postIfCurrent)
    {
        string sid = MiaoNetEmojiRegistry.GetAvatarEmojiId(player.ID);
        postIfCurrent(() => MiaoNetEmojiRegistry.RegisterAvatar(sid, GFX.Gui["miaonet/placeholder_avatar"]));
        _ = LoadAsync(sid, player, postIfCurrent);
    }

    public static void Unload() => MiaoNetEmojiRegistry.UnregisterAvatars();

    private async Task LoadAsync(string sid, OnlinePlayer player, Action<Action> postIfCurrent)
    {
        PlayerInfo playerInfo = player.Info;
        int playerID = player.ID;
        try
        {
            if (string.IsNullOrEmpty(playerInfo.AvatarUrl))
            {
                postIfCurrent(() => MiaoNetEmojiRegistry.RegisterAvatar(sid, GFX.Gui["miaonet/missing_avatar"]));
                return;
            }

            if (!Uri.TryCreate(playerInfo.AvatarUrl, UriKind.Absolute, out Uri? uri))
            {
                Logger.Warn(LT.MiaoNetAvatar, $"Invalid URL \"{playerInfo.AvatarUrl}\" for player {playerInfo.DisplayName}.");
                postIfCurrent(() => MiaoNetEmojiRegistry.RegisterAvatar(sid, GFX.Gui["miaonet/missing_avatar"]));
                return;
            }

            string avatarPath = await AvatarManager.GetAsync(uri);

            postIfCurrent(() =>
            {
                VirtualTexture? avatarTexture = null;
                try
                {
                    avatarTexture = VirtualContent.CreateTexture(avatarPath);
                    MiaoNetEmojiRegistry.RegisterAvatar(sid, new MTexture(avatarTexture), avatarTexture);
                    avatarTexture = null;
                    player.AvatarPath = avatarPath;
                    Loaded?.Invoke(player);
                }
                catch (Exception e)
                {
                    avatarTexture?.Dispose();
                    Logger.Error(LT.MiaoNetAvatar, $"Failed to create a texture from \"{playerInfo.AvatarUrl}\" for player {playerInfo.DisplayName}.");
                    Logger.LogDetailed(e);
                    MiaoNetEmojiRegistry.RegisterAvatar(sid, GFX.Gui["miaonet/missing_avatar"]);
                }
            });
        }
        catch (Exception e)
        {
            Logger.Error(
                LT.MiaoNetAvatar,
                $"Error while preparing the avatar of {playerInfo} (id {playerID}), url: {playerInfo.AvatarUrl}."
            );
            Logger.LogDetailed(e);
            postIfCurrent(() => MiaoNetEmojiRegistry.RegisterAvatar(sid, GFX.Gui["miaonet/missing_avatar"]));
        }
    }
}
