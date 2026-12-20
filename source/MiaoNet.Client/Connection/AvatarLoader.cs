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
    public void Load(
        int playerID,
        PlayerInfo playerInfo,
        AvatarConfig avatarConfig,
        Action<Action> postIfCurrent
    )
    {
        string sid = MiaoNetEmojiRegistry.GetAvatarEmojiId(playerID);
        postIfCurrent(() => RegisterAvatar(sid, GFX.Gui["miaonet/placeholder_avatar"], avatarConfig));
        _ = LoadAsync(sid, playerID, playerInfo, avatarConfig, postIfCurrent);
    }

    public static void Unload() => MiaoNetEmojiRegistry.UnregisterAvatars();

    private static async Task LoadAsync(
        string sid,
        int playerID,
        PlayerInfo playerInfo,
        AvatarConfig avatarConfig,
        Action<Action> postIfCurrent
    )
    {
        try
        {
            if (string.IsNullOrEmpty(playerInfo.AvatarUrl))
            {
                postIfCurrent(() => RegisterAvatar(sid, GFX.Gui["miaonet/missing_avatar"], avatarConfig));
                return;
            }

            if (!Uri.TryCreate(playerInfo.AvatarUrl, UriKind.Absolute, out Uri? uri))
            {
                Logger.Warn(LT.MiaoNetAvatar, $"Invalid URL \"{playerInfo.AvatarUrl}\" for player {playerInfo.DisplayName}.");
                postIfCurrent(() => RegisterAvatar(sid, GFX.Gui["miaonet/missing_avatar"], avatarConfig));
                return;
            }

            string avatarPath = await AvatarManager.GetAsync(uri);

            postIfCurrent(() =>
            {
                VirtualTexture? avatarTexture = null;
                try
                {
                    avatarTexture = VirtualContent.CreateTexture(avatarPath);
                    RegisterAvatar(sid, new MTexture(avatarTexture), avatarConfig, avatarTexture);
                    avatarTexture = null;
                }
                catch (Exception e)
                {
                    avatarTexture?.Dispose();
                    Logger.Error(LT.MiaoNetAvatar, $"Failed to create a texture from \"{playerInfo.AvatarUrl}\" for player {playerInfo.DisplayName}.");
                    Logger.LogDetailed(e);
                    RegisterAvatar(sid, GFX.Gui["miaonet/missing_avatar"], avatarConfig);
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
            postIfCurrent(() => RegisterAvatar(sid, GFX.Gui["miaonet/missing_avatar"], avatarConfig));
        }
    }

    private static void RegisterAvatar(
        string sid,
        MTexture source,
        AvatarConfig avatarConfig,
        VirtualTexture? ownedSource = null
    )
    {
        if (avatarConfig.Shape == AvatarShape.Rectangle)
        {
            MiaoNetEmojiRegistry.RegisterAvatar(sid, source, ownedSource);
            return;
        }

        VirtualTexture shapedTexture = AvatarTextureProcessor.CreateShapedTexture(source, avatarConfig.Shape);
        bool registered = false;
        try
        {
            MiaoNetEmojiRegistry.RegisterAvatar(sid, new MTexture(shapedTexture), shapedTexture);
            registered = true;
            ownedSource?.Dispose();
        }
        finally
        {
            if (!registered)
                shapedTexture.Dispose();
        }
    }
}
