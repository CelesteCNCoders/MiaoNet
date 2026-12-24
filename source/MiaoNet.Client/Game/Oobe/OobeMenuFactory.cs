using Celeste.Mod.UI;
using Microsoft.Xna.Framework.Input;

namespace Celeste.Mod.MiaoNet;

internal sealed class OobeMenuFactory
{
    private const float ColumnX = 1080f;
    private const float CenteredX = 960f;
    private const float ColumnMinWidth = 780f;
    private const string CommunityGuideUrl =
        "https://bbs.celemiao.com/d/531-wei-lan-miaonet-qun-fu-lian-ji-shang-shou-zhi-nan";

    private readonly Action<OobeStep, bool> navigate;
    private readonly Action exit;
    private readonly Action<TextMenu> openEditor;

    internal OobeMenuFactory(Action<OobeStep, bool> navigate, Action exit, Action<TextMenu> openEditor)
    {
        this.navigate = navigate;
        this.exit = exit;
        this.openEditor = openEditor;
    }

    private void Navigate(OobeStep target, bool back = false) => navigate(target, back);

    private static void OpenCommunityGuide() => _ = SDL2.SDL.SDL_OpenURL(CommunityGuideUrl);

    internal TextMenu Create(OobeStep step)
    {
        MiaoNetModuleSettings settings = MiaoNetModule.Settings;
        bool column = OobePanelCatalog.GetBlocks(step, settings) is not null;

        var menu = new TextMenu { BatchMode = true };
        if (column)
        {
            // the left panel holds the screenshots and the explanations of the page, so the menu
            // only has to hold the interactive items and moves into the right column
            menu.Justify = new Vector2(0f, 0.5f);
            menu.MinWidth = ColumnMinWidth;
        }

        switch (step)
        {
            case OobeStep.Welcome:
                menu.Add(new TextMenu.Header(Dialog.Get("miaonet_oobe_title")));
                menu.Add(new TextMenu.SubHeader(Dialog.Clean("miaonet_oobe_welcome"), false));
                menu.Add(new TextMenu.SubHeader(""));
                menu.Add(new TextMenu.Button(Dialog.Get("miaonet_oobe_start")).Pressed(() => Navigate(OobeStep.Login)));
                var skip = new TextMenu.Button(Dialog.Get("miaonet_oobe_button_skip")).Pressed(exit);
                menu.Add(skip);
                skip.AddDescription(menu, Dialog.Clean("miaonet_oobe_button_skip_tip"));
                break;

            case OobeStep.Login:
                menu.Add(new TextMenu.Header(Dialog.Get("miaonet_oobe_login_header")));
                AddLoginItems(menu);
                AddNavigation(menu, step);
                break;

            case OobeStep.Connect:
                menu.Add(new TextMenu.Header(Dialog.Get("miaonet_oobe_connect_header")));
                AddConnectionItems(menu, settings);
                AddNavigation(menu, step);
                break;

            case OobeStep.PlayerList:
                menu.Add(new TextMenu.Header(Dialog.Get("miaonet_oobe_playerlist_header")));
                menu.Add(CreateBindingDisplay(Dialog.Get("miaonet_options_button_player_list"), settings.PlayerListButton));
                menu.Add(CreateBindingDisplay(Dialog.Get("miaonet_options_button_player_list_scroll_up"), settings.PlayerListScrollUp));
                menu.Add(CreateBindingDisplay(Dialog.Get("miaonet_options_button_player_list_scroll_down"), settings.PlayerListScrollDown));
                AddNavigation(menu, step);
                break;

            case OobeStep.Chat:
                menu.Add(new TextMenu.Header(Dialog.Get("miaonet_oobe_chat_header")));
                menu.Add(CreateBindingDisplay(Dialog.Get("miaonet_options_button_chat"), settings.ChatButton));
                AddNavigation(menu, step);
                break;

            case OobeStep.Commands:
                menu.Add(new TextMenu.Header(Dialog.Get("miaonet_oobe_command_header")));
                menu.Add(CreateBindingDisplay(Dialog.Get("miaonet_options_button_chat_command"), settings.ChatCommandButton));
                AddNavigation(menu, step);
                break;

            case OobeStep.Players:
                menu.Add(new TextMenu.Header(Dialog.Get("miaonet_oobe_players_header")));
                AddNavigation(menu, step);
                break;

            case OobeStep.EmoteShortcut:
                menu.Add(new TextMenu.Header(Dialog.Get("miaonet_oobe_emote_shortcut_header")));
                AddNavigation(menu, step);
                break;

            case OobeStep.EmoteCommand:
                menu.Add(new TextMenu.Header(Dialog.Get("miaonet_oobe_emote_command_header")));
                AddNavigation(menu, step);
                break;

            case OobeStep.EmoteEditor:
                menu.Add(new TextMenu.Header(Dialog.Get("miaonet_oobe_emote_editor_header")));
                menu.Add(new TextMenu.SubHeader(Dialog.Clean("miaonet_oobe_emote_editor_desc"), false));
                menu.Add(new TextMenu.SubHeader(""));
                menu.Add(new TextMenu.OnOff(
                    Dialog.Get("miaonet_options_emote_editor_mouse"), settings.UseMouseInEmoteEditor
                ).Change(v => settings.UseMouseInEmoteEditor = v));
                menu.Add(new TextMenu.Button(Dialog.Get("miaonet_options_emote_editor"))
                    .Pressed(() => openEditor(menu)));
                AddNavigation(menu, step);
                break;

            case OobeStep.Teleport:
                menu.Add(new TextMenu.Header(Dialog.Get("miaonet_oobe_teleport_header")));
                menu.Add(new TextMenu.SubHeader(Dialog.Clean("miaonet_oobe_teleport_desc"), false));
                AddNavigation(menu, step);
                break;

            case OobeStep.Watch:
                menu.Add(new TextMenu.Header(Dialog.Get("miaonet_oobe_watch_header")));
                menu.Add(new TextMenu.SubHeader(Dialog.Clean("miaonet_oobe_watch_desc"), false));
                AddNavigation(menu, step);
                break;

            case OobeStep.Mention:
                menu.Add(new TextMenu.Header(Dialog.Get("miaonet_oobe_mention_header")));
                menu.Add(new OobeParagraphItem(
                    "miaonet_oobe_mention_desc", false,
                    OobeParagraphLayout.InputButton(Input.MenuUp), OobeParagraphLayout.InputButton(Input.MenuDown), OobeParagraphLayout.InputKey(Keys.Tab)
                ));
                AddNavigation(menu, step);
                break;

            case OobeStep.Interactions:
                menu.Add(new TextMenu.Header(Dialog.Get("miaonet_oobe_interactions_header")));
                menu.Add(new TextMenu.SubHeader(Dialog.Clean("miaonet_oobe_interactions_desc"), false));
                menu.Add(new TextMenu.SubHeader(""));
                menu.Add(new TextMenu.OnOff(
                    Dialog.Get("miaonet_options_player_interactions"), settings.PlayerInteractions
                ).Change(v => settings.PlayerInteractions = v));
                AddNavigation(menu, step);
                break;

            case OobeStep.Channel:
                menu.Add(new TextMenu.Header(Dialog.Get("miaonet_oobe_channel_header")));
                AddNavigation(menu, step);
                break;

            case OobeStep.ChannelPrivate:
                menu.Add(new TextMenu.Header(Dialog.Get("miaonet_oobe_channel_private_header")));
                AddNavigation(menu, step);
                break;

            case OobeStep.ChatScopes:
                // the explanation and the screenshot of this page are drawn by the left panel
                menu.Add(new TextMenu.Header(Dialog.Get("miaonet_oobe_chat_scopes_header")));
                AddNavigation(menu, step);
                break;

            case OobeStep.PhotoMode:
                menu.Add(new TextMenu.Header(Dialog.Get("miaonet_oobe_photo_header")));
                AddNavigation(menu, step);
                break;

            case OobeStep.Fireworks:
            {
                menu.Add(new TextMenu.Header(Dialog.Get("miaonet_oobe_fireworks_header")));
                menu.Add(CreateBindingDisplay(Dialog.Get("miaonet_options_button_create_fireworks"), settings.CreateFireworksButton));

                var fireworks = new TextMenu.OnOff(
                    Dialog.Get("miaonet_options_fireworks"), settings.Fireworks
                ).Change(v => settings.Fireworks = v);
                menu.Add(fireworks);
                fireworks.AddDescription(menu, Dialog.Clean("miaonet_options_fireworks_tip"));

                AddNavigation(menu, step);
                break;
            }

            case OobeStep.Alchemy:
                menu.Add(new TextMenu.Header(Dialog.Get("miaonet_oobe_alchemy_header")));
                menu.Add(new TextMenu.SubHeader(Dialog.Clean("miaonet_oobe_alchemy_desc"), false));
                AddNavigation(menu, step);
                break;

            case OobeStep.LiveMode:
            {
                menu.Add(new TextMenu.Header(Dialog.Get("miaonet_oobe_livemode_header")));
                menu.Add(new TextMenu.SubHeader(Dialog.Clean("miaonet_oobe_livemode_desc"), false));
                menu.Add(new TextMenu.SubHeader(""));

#if USE_CELEMIAO_AUTH || DEBUG
                var liveMode = new TextMenu.OnOff(
                    Dialog.Get("miaonet_options_live_mode"), settings.LiveMode
                ).Change(v => settings.LiveMode = v);
                menu.Add(liveMode);
                liveMode.AddDescription(menu, Dialog.Clean("miaonet_options_live_mode_tip"));
#endif

                AddNavigation(menu, step);
                break;
            }

            case OobeStep.Interface:
            {
                menu.Add(new TextMenu.Header(Dialog.Get("miaonet_oobe_interface_header")));
                menu.Add(new TextMenu.SubHeader(Dialog.Clean("miaonet_oobe_interface_desc"), false));
                menu.Add(new TextMenu.SubHeader(""));

                menu.Add(new TextMenuExt.IntSlider(
                    Dialog.Get("miaonet_options_player_list_ui_scale"), 1, 20, settings.PlayerListUIScale
                ).Change(v => settings.PlayerListUIScale = v));
                menu.Add(new TextMenuExt.IntSlider(
                    Dialog.Get("miaonet_options_chat_ui_scale"), 1, 20, settings.ChatUIScale
                ).Change(v => settings.ChatUIScale = v));
                menu.Add(new TextMenuExt.IntSlider(
                    Dialog.Get("miaonet_options_chat_message_padding"), 0, 8, settings.ChatMessagePadding
                ).Change(v => settings.ChatMessagePadding = v));

                AddNavigation(menu, step);
                break;
            }

            case OobeStep.Finish:
                menu.Add(new TextMenu.Header(Dialog.Get("miaonet_oobe_finish_header")));
                menu.Add(new TextMenu.SubHeader(Dialog.Clean("miaonet_oobe_finish_desc"), false));
                menu.Add(new TextMenu.Button(Dialog.Get("miaonet_oobe_finish_guide_in_browser"))
                    .Pressed(OpenCommunityGuide));
                AddNavigation(menu, step);
                break;
        }

        menu.BatchMode = false;
        menu.Position = new Vector2(column ? ColumnX : CenteredX, 540f);

        // "TextMenu.Insert" already selects the first item while the menu is being built, which
        // happens before "AddDescription" attached its OnEnter handler. Selecting it again fires
        // that handler, so the description of the first item fades in right away instead of only
        // after the selection left and returned to it.
        menu.FirstSelection();

        return menu;
    }

#if USE_CELEMIAO_AUTH
    private static void AddLoginItems(TextMenu menu)
    {
        var login = new TextMenu.Button(Dialog.Get("miaonet_options_login"))
            .Pressed(MenuMiaoNetOptions.StartLogin);
        menu.Add(login);
        login.AddDescription(menu, Dialog.Clean("miaonet_options_login_tip"));

        string? name = MiaoNetModule.Settings.LastName;
        if (name is not null)
            menu.Add(new TextMenu.Button(Dialog.Get("miaonet_options_last_logged_in_name") + name) { Selectable = false });
    }
#else
    // without CeleMiao auth there is nothing to log into, the identity is set in the options directly
    private static void AddLoginItems(TextMenu menu)
        => menu.Add(new TextMenu.SubHeader(Dialog.Clean("miaonet_oobe_login_local"), false));
#endif

    private static void AddConnectionItems(TextMenu menu, MiaoNetModuleSettings settings)
    {
        var context = MiaoNetModule.Instance.MiaoNetContext;

        menu.Add(new TextMenu.OnOff(
            Dialog.Get("miaonet_options_connected"), context.HasConnection
        ).Change(v =>
        {
            if (v)
                context.Connect();
            else
                context.Disconnect();
        }));

        menu.Add(new TextMenu.OnOff(
            Dialog.Get("miaonet_options_connect_on_game_start"), settings.ConnectOnGameStart
        ).Change(v => settings.ConnectOnGameStart = v));
    }

    // display only: the tour shows which keys are actually bound, editing happens in the MiaoNet options
    private static TextMenu.Setting CreateBindingDisplay(string label, ButtonBinding binding)
        => new(label, binding.Binding, false) { Selectable = false };

    private void AddNavigation(TextMenu menu, OobeStep step)
    {
        menu.Add(new TextMenu.SubHeader(""));

        if (step == OobeStep.Finish)
        {
            menu.Add(new TextMenu.Button(Dialog.Get("miaonet_oobe_finish")).Pressed(exit));
            menu.Add(new TextMenu.Button(Dialog.Get("miaonet_oobe_prev")).Pressed(() => Navigate(OobeStepCatalog.Previous(step), back: true)));
            return;
        }

        if ((int)step > (int)OobeStep.Welcome)
            menu.Add(new TextMenu.Button(Dialog.Get("miaonet_oobe_prev")).Pressed(() => Navigate(OobeStepCatalog.Previous(step), back: true)));
        menu.Add(new TextMenu.Button(Dialog.Get("miaonet_oobe_next")).Pressed(() => Navigate(OobeStepCatalog.Next(step))));
    }

}
