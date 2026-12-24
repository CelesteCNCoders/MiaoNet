using Microsoft.Xna.Framework.Input;

namespace Celeste.Mod.MiaoNet;

internal static class OobePanelCatalog
{
    internal static List<OobePanelLayout.Block>? GetBlocks(OobeStep step, MiaoNetModuleSettings settings)
    {
        switch (step)
        {
            case OobeStep.Login:
                return
                [
                    new OobePanelLayout.TextBlock("miaonet_oobe_login_desc"),
                    new OobePanelLayout.ImageRow(OobeScreenshots.LoginInGame)
                ];

            case OobeStep.Connect:
                return
                [
                    new OobePanelLayout.TextBlock("miaonet_oobe_connect_desc"),
                    new OobePanelLayout.ImageRow(OobeScreenshots.ConnectedToServer)
                ];

            case OobeStep.PlayerList:
                return
                [
                    new OobePanelLayout.TextBlock("miaonet_oobe_playerlist_desc",
                        OobeParagraphLayout.InputButton(settings.PlayerListButton),
                        OobeParagraphLayout.InputButton(settings.PlayerListScrollUp),
                        OobeParagraphLayout.InputButton(settings.PlayerListScrollDown)
                    ),
                    new OobePanelLayout.ImageRow(OobeScreenshots.PlayerList)
                ];

            case OobeStep.Chat:
                return
                [
                    new OobePanelLayout.TextBlock("miaonet_oobe_chat_desc",
                        OobeParagraphLayout.InputButton(settings.ChatButton),
                        OobeParagraphLayout.InputKey(Keys.PageUp),
                        OobeParagraphLayout.InputKey(Keys.PageDown),
                        OobeParagraphLayout.InputKey(Keys.Enter),
                        OobeParagraphLayout.InputKey(Keys.Escape)
                    ),
                    new OobePanelLayout.ImageRow(OobeScreenshots.ChatBox)
                ];

            case OobeStep.Commands:
                return
                [
                    new OobePanelLayout.TextBlock("miaonet_oobe_command_desc"),
                    new OobePanelLayout.ImageRow(OobeScreenshots.CommandAndTabCompletion)
                ];

            case OobeStep.Players:
                return
                [
                    new OobePanelLayout.TextBlock("miaonet_oobe_players_desc"),
                    new OobePanelLayout.ImageRow(OobeScreenshots.PlayersInMap)
                ];

            case OobeStep.EmoteShortcut:
                return
                [
                    new OobePanelLayout.TextBlock("miaonet_oobe_emote_shortcut_desc"),
                    new OobePanelLayout.ImageRow(OobeScreenshots.EmoteByShortcut)
                ];

            case OobeStep.EmoteCommand:
                return
                [
                    new OobePanelLayout.TextBlock("miaonet_oobe_emote_command_desc"),
                    new OobePanelLayout.ImageRow(OobeScreenshots.EmoteByCommand)
                ];

            case OobeStep.Channel:
                return
                [
                    new OobePanelLayout.TextBlock("miaonet_oobe_channel_desc"),
                    new OobePanelLayout.ImageRow(OobeScreenshots.SelfInPublicChannel, OobeScreenshots.PlayersInPublicChannel)
                ];

            case OobeStep.ChannelPrivate:
                return
                [
                    new OobePanelLayout.TextBlock("miaonet_oobe_channel_tip"),
                    new OobePanelLayout.ImageRow(OobeScreenshots.SelfInPrivateChannel, OobeScreenshots.PlayersInPrivateChannel)
                ];

            case OobeStep.ChatScopes:
                return
                [
                    new OobePanelLayout.TextBlock("miaonet_oobe_chat_scopes_desc",
                        OobeParagraphLayout.InputKey(Keys.LeftShift), OobeParagraphLayout.InputKey(Keys.Left), OobeParagraphLayout.InputKey(Keys.Right),
                        OobeParagraphLayout.InputKey(Keys.Tab)
                    ),
                    new OobePanelLayout.ImageRow(OobeScreenshots.ChatBox)
                ];

            case OobeStep.PhotoMode:
                return
                [
                    new OobePanelLayout.TextBlock("miaonet_oobe_photo_desc",
                        OobeParagraphLayout.InputMouse(MInput.MouseData.MouseButtons.Left),
                        OobeParagraphLayout.InputMouse(MInput.MouseData.MouseButtons.Middle),
                        OobeParagraphLayout.InputMouse(MInput.MouseData.MouseButtons.Right)
                    ),
                    new OobePanelLayout.ImageRow(OobeScreenshots.GroupPhoto)
                ];

            case OobeStep.Fireworks:
                return
                [
                    new OobePanelLayout.TextBlock("miaonet_oobe_photo_tip", OobeParagraphLayout.InputButton(settings.CreateFireworksButton)),
                    new OobePanelLayout.ImageRow(OobeScreenshots.Fireworks)
                ];

            default:
                return null;
        }
    }

}
