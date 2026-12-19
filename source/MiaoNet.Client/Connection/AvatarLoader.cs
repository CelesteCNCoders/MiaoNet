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
    public void Load(int playerID, PlayerInfo playerInfo, Action<Action> postIfCurrent)
        => _ = LoadAsync(playerID, playerInfo, postIfCurrent);

    private static async Task LoadAsync(int playerID, PlayerInfo playerInfo, Action<Action> postIfCurrent)
    {
        string sid = $"\0mn_avt_{playerID}";

        void RegisterAvatar(MTexture texture)
        {
            MTexture emojiTexture = texture.GetSubtexture(0, 0, texture.Width, texture.Height);
            Emoji.Register(sid, emojiTexture, 64, 64);
            Emoji.Fill(MiaoNetFont.ENZhsFont);
        }

        try
        {
            if (string.IsNullOrEmpty(playerInfo.AvatarUrl))
            {
                postIfCurrent(() => RegisterAvatar(GFX.Gui["miaonet/missing_avatar"]));
                return;
            }

#if !USE_CELEMIAO_AUTH
            const string PortraitPrefix = "mn_atlases://";
            if (playerInfo.AvatarUrl.StartsWith(PortraitPrefix, StringComparison.OrdinalIgnoreCase))
            {
                string portraitPath = playerInfo.AvatarUrl[PortraitPrefix.Length..];
                postIfCurrent(() =>
                {
                    if (GFX.Portraits.Has(portraitPath))
                        RegisterAvatar(GFX.Portraits[portraitPath]);
                    else
                    {
                        Logger.Warn(LT.MiaoNetAvatar, $"Portrait texture \"{portraitPath}\" does not exist for player {playerInfo.DisplayName}.");
                        RegisterAvatar(GFX.Gui["miaonet/missing_avatar"]);
                    }
                });
                return;
            }
#endif

            if (!Uri.TryCreate(playerInfo.AvatarUrl, UriKind.Absolute, out Uri? uri))
            {
                Logger.Warn(LT.MiaoNetAvatar, $"Invalid URL \"{playerInfo.AvatarUrl}\" for player {playerInfo.DisplayName}.");
                postIfCurrent(() => RegisterAvatar(GFX.Gui["miaonet/missing_avatar"]));
                return;
            }

            string avatarPath = await AvatarManager.GetAsync(uri);

            postIfCurrent(() =>
            {
                MTexture tex;
                try
                {
                    tex = new(VirtualContent.CreateTexture(avatarPath));
                }
                catch (Exception e)
                {
                    Logger.Error(LT.MiaoNetAvatar, $"Failed to create a texture from \"{playerInfo.AvatarUrl}\" for player {playerInfo.DisplayName}.");
                    Logger.LogDetailed(e);
                    tex = GFX.Gui["miaonet/missing_avatar"];
                }
                RegisterAvatar(tex);
            });
        }
        catch (Exception e)
        {
            Logger.Error(
                LT.MiaoNetAvatar,
                $"Error while preparing the avatar of {playerInfo} (id {playerID}), url: {playerInfo.AvatarUrl}."
            );
            Logger.LogDetailed(e);
        }
    }
}
