using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Runtime.InteropServices;
using Celeste.Mod.ChatInputBox;
using MiaoNet.ClientShared;
using MiaoNet.Shared;

namespace Celeste.Mod.MiaoNet;

partial class MiaoNetCommand
{
    public static readonly IReadOnlyList<MiaoNetCommand> Commands;

    static MiaoNetCommand()
    {
        Commands = [
            new MiaoNetCommand(
                name: "help",
                aliases: [ "?", "？", "h" ],
                segments: [],
                captureRestSegments: false,
                onExecute: new ExecuteHandler(Help)
            ),
            new MiaoNetCommand(
                name: "help-command",
                aliases: [ "??", "？？", "hc" ],
                segments: [CommandSegmentType.Text],
                captureRestSegments: false,
                onExecute: new ExecuteHandler(HelpCommand)
            ),
            new MiaoNetCommand(
                name: "say",
                aliases: null,
                segments: [CommandSegmentType.Text],
                captureRestSegments: true,
                onExecute: new ExecuteHandler(Say)
            ),
            new MiaoNetCommand(
                name: "emote",
                aliases: [ "e" ],
                segments: [CommandSegmentType.Text],
                captureRestSegments: true,
                onExecute: new ExecuteHandler(Emote)
            ),
            new MiaoNetCommand(
                name: "teleport-no-session",
                aliases: [ "tpns" ],
                segments: [CommandSegmentType.PlayerSameChannel],
                captureRestSegments: false,
                onExecute: new ExecuteHandler(TeleportNoSession)
            ),
            new MiaoNetCommand(
                name: "teleport-with-session",
                aliases: [ "tpws" ],
                segments: [CommandSegmentType.PlayerSameChannel],
                captureRestSegments:false,
                onExecute: new ExecuteHandler(TeleportWithSession)
            ),
            new MiaoNetCommand(
                name: "whisper",
                aliases: [ "w", "msg" ],
                segments: [CommandSegmentType.Player, CommandSegmentType.Text],
                captureRestSegments: true,
                onExecute: new ExecuteHandler(Whisper)
            ),
            new MiaoNetCommand(
                name: "teleport",
                aliases: [ "tp" ],
                segments: [CommandSegmentType.PlayerSameChannel],
                captureRestSegments: false,
                onExecute: new ExecuteHandler(Teleport)
            ),
            new MiaoNetCommand(
                name: "clear",
                aliases: [ "cls" ],
                segments: [],
                captureRestSegments: false,
                onExecute: new ExecuteHandler(Clear)
            ),
            new MiaoNetCommand(
                name: "back",
                aliases: null,
                segments: [],
                captureRestSegments: false,
                onExecute: new ExecuteHandler(Back)
            ),
            new MiaoNetCommand(
                name: "group-photo-mode",
                aliases: [ "gpm", "hy" ],
                segments: [],
                captureRestSegments: false,
                onExecute: new ExecuteHandler(GroupPhotoMode)
            ),
            new MiaoNetCommand(
                name: "interactions",
                aliases: ["int"],
                segments: [],
                captureRestSegments: false,
                onExecute: new ExecuteHandler(Interactions)
            ),
            new MiaoNetCommand(
                name: "locate",
                aliases: [ "lc" ],
                segments: [CommandSegmentType.PlayerSameChannel],
                captureRestSegments: false,
                onExecute: new ExecuteHandler(Locate)
            ),
            new MiaoNetCommand(
                name: "mod-share",
                aliases: ["ms"],
                segments: [],
                captureRestSegments: false,
                onExecute: new ExecuteHandler(ModShare)
            ),
            new MiaoNetCommand(
                name: "here",
                aliases: null,
                segments: [CommandSegmentType.HereScope],
                captureRestSegments: false,
                onExecute: new ExecuteHandler(Here)
            ),
            new MiaoNetCommand(
                name: "watch",
                aliases: [ "wt" ],
                segments: [CommandSegmentType.PlayerSameMap],
                captureRestSegments: false,
                onExecute: new ExecuteHandler(Watch)
            ),
            new MiaoNetCommand(
                name: "unwatch",
                aliases: [ "uw", "uwt" ],
                segments: [],
                captureRestSegments: false,
                onExecute: new ExecuteHandler(Unwatch)
            ),
            new MiaoNetCommand(
                name: "chat",
                aliases: [ "c" ],
                segments: [CommandSegmentType.ChatChannelType],
                captureRestSegments: false,
                onExecute: new ExecuteHandler(ChatType)
            ),
            new MiaoNetCommand(
                name: "random-teleport",
                aliases: [ "rtp" ],
                segments: [],
                captureRestSegments: false,
                onExecute: new ExecuteHandler(RandomTeleport)
            ),
            new MiaoNetCommand(
                name: "channel",
                aliases: [ "join" ],
                segments: [CommandSegmentType.Channel],
                captureRestSegments: true,
                onExecute: new ExecuteHandler(Channel)
            )
        ];
    }

    private static string PlayerIsSelf => Dialog.Clean("miaonet_command_status_player_is_self");
    private static string PlayerNotFound => Dialog.Clean("miaonet_command_status_player_not_found");
    private static string PlayerNotInMap => Dialog.Clean("miaonet_command_status_player_not_in_map");
    private static string NoAvailablePlayer => Dialog.Clean("miaonet_command_status_no_available_player");
    private static string NeedInMap => Dialog.Clean("miaonet_command_status_need_in_level");
    private static string CommandHelpTitle => Dialog.Clean("miaonet_command_help_title");
    private static string CommandHelpNotFound => Dialog.Clean("miaonet_command_help_not_found");

#pragma warning disable CA1305

    private static string? Say(Context context)
    {
        if (MiaoNetModule.Settings.LiveMode)
            return Dialog.Get("miaonet_chat_disabled");

        string content = context.Segments[0].Replace(@"\", @"\\", StringComparison.Ordinal);
        context.MiaoNetContext.ChatComponent.SendChat(content);
        return null;
    }

    private static string? Emote(Context context)
    {
        string text = context.Segments[0];
        var c = context.MiaoNetContext.EmoteComponent;
        bool success;
        if (EmoteData.TryParse(text, out EmoteData emoteData))
            success = c.SendEmote(emoteData);
        else
            success = c.SendEmote(text);
        if (!success)
            return NeedInMap;
        return null;
    }

    #region Teleport
    private static bool NotifyTeleportBehaviourOnce(Context context)
    {
        if (MiaoNetModule.Settings.TippedTeleport)
            return false;

        MiaoNetModule.Settings.TippedTeleport = true;
        MiaoNetModule.Instance.SaveSettings();
        foreach (var item in Dialog.Clean("miaonet_commands_teleport_notice").EnumerateLines())
            context.TipMessage(item.ToString());
        return true;
    }

    private static string? TeleportNoSession(Context context)
    {
        if (NotifyTeleportBehaviourOnce(context))
            return null;

        if (!TryConsumeTeleport(context))
        {
            return PFormat.Format(Dialog.Get("miaonet_commands_teleport_failed_exceed_limit"));
        }

        string? error;

        error = GetSameChannelPlayer(context, context.Segments[0], out var player);
        if (error is not null)
            return error;

        return TeleportNoSessionTo(context, player!);
    }

    private static string? TeleportNoSessionTo(Context context, OnlinePlayer player)
    {
        if (!TryConsumeTeleport(context))
        {
            return PFormat.Format(Dialog.Get("miaonet_commands_teleport_failed_exceed_limit"));
        }

        string? error = EnsurePlayerInExistedMap(context, player!, out AreaData? area);
        if (error is not null)
            return error;

        PlayerLocation loc = player!.Location;
        AreaKey areaKey = new(area!.ID, loc.Map.AreaMode);
        bool moveToDebugSave = MiaoNetModule.Settings.TeleportTempSave;
        var tpInfo = new TeleportInfo(moveToDebugSave, null, areaKey, loc.Room);
        StartTeleportRoutine(
            context, tpInfo,
            () => NoticeTeleportFinished(context, moveToDebugSave, true, player.Info.Name)
        );

        return null;
    }

    private static string? TeleportWithSession(Context context)
    {
        if (NotifyTeleportBehaviourOnce(context))
            return null;

        string? error;

        error = GetSameChannelPlayer(context, context.Segments[0], out var player);
        if (error is not null)
            return error;

        return TeleportWithSessionTo(context, player!);
    }

    private static string? TeleportWithSessionTo(Context context, OnlinePlayer player)
    {
        if (!TryConsumeTeleport(context))
        {
            return PFormat.Format(Dialog.Get("miaonet_commands_teleport_failed_exceed_limit"));
        }

        string? error = EnsurePlayerInExistedMap(context, player!, out AreaData? area);
        if (error is not null)
            return error;

        PlayerLocation loc = player!.Location;
        AreaKey areaKey = new(area!.ID, loc.Map.AreaMode);

        context.TipMessage(PFormat.Format(Dialog.Get("miaonet_commands_teleport_tip"), player.Info.Name));

        context.Request(new PacketTeleportRequest(player.ID), OnCompleted);

        void OnCompleted(RequestResult<PacketTeleportResponse> result)
        {
            if (result.Kind is RequestResultKind.ConnectionEnded)
                return;

            if (!result.TryGetResponse(out var response))
            {
                string reasonKey = result.Kind switch
                {
                    RequestResultKind.TimedOut => "miaonet_commands_teleport_timeout",
                    RequestResultKind.Canceled => "miaonet_commands_teleport_canceled",
                    _ => RequestFailureReasonKey(result.Kind),
                };
                context.TipErrorMessage(Dialog.Get(reasonKey));
                return;
            }

            if (response.IsFailed)
            {
                context.TipErrorMessage(
                    PFormat.Format(
                        Dialog.Get("miaonet_commands_teleport_failed_tip"),
                        Dialog.Get($"miaonet_commands_teleport_failed_{response.FailedReason}")
                    )
                );
                return;
            }
            bool moveToDebugSave = MiaoNetModule.Settings.TeleportTempSave;
            var sessionData = response.Session;
            var tpInfo = new TeleportInfo(moveToDebugSave, sessionData, areaKey, loc.Room);
            StartTeleportRoutine(
                context, tpInfo,
                () => NoticeTeleportFinished(context, moveToDebugSave, false, player.Info.Name)
            );
        }

        return null;
    }

    private static void StartTeleportRoutine(Context context, TeleportInfo teleportInfo, Action onFinished)
    {
        Entity e = new();
        e.Add(new Coroutine(MoveToRoutine(context, teleportInfo, onFinished)));
        Engine.Scene.Add(e);

        static IEnumerator MoveToRoutine(Context context, TeleportInfo teleportInfo, Action onFinished)
        {
            Level? level = Engine.Scene as Level;

            ScreenWipe wipe;
            if (level is not null)
            {
                level.DoScreenWipe(false);
                wipe = level.Wipe;
            }
            else
            {
                wipe = new WindWipe(Engine.Scene, false);
            }

            wipe.EndTimer = float.PositiveInfinity;

            yield return wipe.Wait();

            if (teleportInfo.MoveToDebugSave)
            {
                if (level is not null && SaveData.Instance.FileSlot != -1)
                {
                    context.MiaoNetContext.MainComponent.LastLocationBeforeTeleport =
                         (level.Session, SaveData.Instance, SaveData.Instance.FileSlot);

                    // save data first
                    UserIO.SaveHandler(true, true);
                    // once saved, the routine will be null
                    while (Celeste.SaveRoutine is not null)
                        yield return null;
                    if (UserIO.SavingResult == false)
                        yield return null;
                }

                // switch to debug save
                SaveData.InitializeDebugMode();
                var ins = SaveData.Instance;
                SafeGuard.Assert(ins.DebugMode);
                ins.VariantMode = true;
                ins.AssistMode = true;
                ins.CheatMode = true;
            }
            else
            {
                // ensure at least there's a save
                if (SaveData.Instance is null)
                    SaveData.InitializeDebugMode();
            }

            // create the session (it relies static SaveData instance)
            Session session;
            if (teleportInfo.SessionData is not null)
                session = teleportInfo.SessionData.CreateSession(teleportInfo.AreaKey, teleportInfo.MapRoom);
            else
                session = new Session(teleportInfo.AreaKey, teleportInfo.MapRoom);

            // then goto the level
            if (teleportInfo.SessionData is not null)
                MiaoNetModule.NextPlayerSpawnPosition = teleportInfo.SessionData.Position;
            Engine.Scene = new LevelLoader(session)
            {
                PlayerIntroTypeOverride = Player.IntroTypes.Respawn
            };
            onFinished();

            yield break;
        }
    }

    private static void NoticeTeleportFinished(Context context, bool moveToDebugSave, bool noSession, string playerName)
    {
        string msg = PFormat.Format(
            Dialog.Get(
                noSession
                ? "miaonet_commands_teleport_success_nosession"
                : "miaonet_commands_teleport_success"
            ), playerName
        );
        context.TipMessage(msg);
        if (moveToDebugSave)
            context.TipMessage(Dialog.Get("miaonet_commands_teleport_back_notice"));
    }

    private static string? Back(Context context)
    {
        var mc = context.MiaoNetContext.MainComponent;
        var lt = mc.LastLocationBeforeTeleport;
        if (lt.session is null)
            return Dialog.Get("miaonet_commands_back_no_back");

        SaveData.Start(lt.saveData, lt.slot);
        LevelEnter.Go(lt.session, true);
        context.TipMessage(Dialog.Get("miaonet_commands_back_backed"));
        mc.LastLocationBeforeTeleport = (null, null, 0);

        return null;
    }

    private static string? Teleport(Context context)
        => MiaoNetModule.Settings.TeleportBehaviour switch
        {
            TeleportBehaviour.NoSession => TeleportNoSession(context),
            TeleportBehaviour.WithSession => TeleportWithSession(context),
            _ => null,
        };

    private static string? RandomTeleport(Context context)
    {
        var error = GetRandomNotSelfPlayer(context, out var player);
        if (error is not null)
            return error;

        return MiaoNetModule.Settings.TeleportBehaviour switch
        {
            TeleportBehaviour.NoSession => TeleportNoSessionTo(context, player!),
            TeleportBehaviour.WithSession => TeleportWithSessionTo(context, player!),
            _ => null,
        };
    }
    #endregion

    #region Help
    private static string? Help(Context context)
    {
        // == MiaoNet Command Help (2) ==
        // /cmd1 : desc of cmd1 (Aliases: c1, a1)
        // /cmd2 <player> <text> : desc of cmd2
        //     <player> : desc of param1
        //     <text> : desc of param2

        context.TipMessage(PFormat.Format(CommandHelpTitle, Commands.Count));
        foreach (var command in Commands)
            TipCommandHelp(context, command);
        return null;
    }

    private static string? HelpCommand(Context context)
    {
        string name = context.Segments[0];
        MiaoNetCommand? command = Commands.FirstOrDefault(c => c.Name == name || c.Aliases?.Any(a => a == name) == true);

        if (command == null)
            return PFormat.Format(CommandHelpNotFound, name);

        TipCommandHelp(context, command);

        return null;
    }

    private static void TipCommandHelp(Context context, MiaoNetCommand command)
    {
        string commandNameKey = command.Name.Replace('-', '_');
        string commandDescriptionKey = $"miaonet_commands_{commandNameKey}_description";
        context.TipMessage(
                $"/{command.Name} : {Dialog.Get(commandDescriptionKey)}" +
                $"{(command.Aliases is not null ? $" ({string.Join(", ", command.Aliases)})" : null)}"
            );
        if (command.Segments.Count != 0)
        {
            int i = 0;
            foreach (var segment in command.Segments)
            {
                string nameKey = $"miaonet_commands_{commandNameKey}_s{i}_name";
                string description = $"miaonet_commands_{commandNameKey}_s{i}_description";
                context.TipMessage($"    <{Dialog.Get(nameKey)}> : {Dialog.Get(description)}");
                i++;
            }
        }
    }
    #endregion

    private static string? Whisper(Context context)
    {
        if (MiaoNetModule.Settings.LiveMode)
            return Dialog.Get("miaonet_chat_disabled");

        string playerName = context.Segments[0];
        string content = context.Segments[1];

        string? error = GetGlobalPlayer(context, playerName, out OnlinePlayer? player);
        if (error is not null)
            return error;

        context.Request(new PacketSendPrivateChatMessage(player!.ID, content), OnCompleted);

        void OnCompleted(RequestResult<PacketSendPrivateChatMessageResponse> result)
        {
            if (result.Kind is RequestResultKind.ConnectionEnded)
                return;

            if (!result.TryGetResponse(out var response))
            {
                context.TipErrorMessage(Dialog.Get(RequestFailureReasonKey(result.Kind)));
                return;
            }

            switch (response.Result)
            {
            case PacketSendPrivateChatMessageResponse.SendResult.Success:
                context.MiaoNetContext.ChatComponent.OnSentPrivateMessage(response.DateTime, player, content);
                break;
            case PacketSendPrivateChatMessageResponse.SendResult.NoSuchPlayer:
                // TODO localize
                context.TipErrorMessage($"Could not find player {player.Info.Name}");
                break;
            case PacketSendPrivateChatMessageResponse.SendResult.Denied:
                context.TipErrorMessage($"{player.Info.Name} denied your message");
                break;
            }
        }

        return null;
    }

    private static string RequestFailureReasonKey(RequestResultKind kind)
        => kind switch
        {
            RequestResultKind.TimedOut => "miaonet_commands_request_timeout",
            RequestResultKind.Canceled => "miaonet_commands_request_canceled",
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
        };

    private static string? Clear(Context context)
    {
        context.MiaoNetContext.ChatComponent.ClearChat();
        return null;
    }

    private static string? GroupPhotoMode(Context context)
    {
        var settings = MiaoNetModule.Settings;
        bool p = settings.GroupPhotoMode;
        settings.GroupPhotoMode = !p;
        string key = p ? "miaonet_commands_group_photo_mode_off" : "miaonet_commands_group_photo_mode_on";
        context.TipMessage(Dialog.Get(key));
        return null;
    }

    private static string? Interactions(Context context)
    {
        var settings = MiaoNetModule.Settings;
        bool p = settings.PlayerInteractions;
        settings.PlayerInteractions = !p;
        string key = p ? "miaonet_commands_interactions_off" : "miaonet_commands_interactions_on";
        context.TipMessage(Dialog.Get(key));
        return null;
    }

    private static string? Locate(Context context)
    {
        string? error = GetSameChannelPlayer(context, context.Segments[0], out OnlinePlayer? player, allowSelf: true);
        if (error is not null)
            return error;

        PlayerLocation loc = player!.Location;
        if (!loc.IsInMap)
            return PFormat.Format(PlayerNotInMap, player.Info.Name);

        context.MiaoNetContext.PlayerListComponent.HighlightPlayer(player);

        string side = loc.Map.AreaModeCharacter.ToString();
        var area = AreaData.Get(loc.Map.Sid);
        if (area is null || area.Mode.Length <= (int)loc.Map.AreaMode)
        {
            context.MiaoNetContext.ModShareManager.Remember(player);
            string sid = MiaoNetModule.Settings.LiveMode ? "*" : loc.Map.Sid;
            string m = PFormat.Format(Dialog.Get("miaonet_commands_locate_message_map_missing"), player.Info.Name, sid, side);
            context.TipMessage(m);
            return null;
        }

        string mapName = Dialog.Get(area.Name);
        string prefix = PFormat.Format(Dialog.Get("miaonet_commands_locate_message"), player.Info.Name);
        int split = prefix.IndexOf("(1)", StringComparison.Ordinal);
        string head = prefix[..split];
        int sideSplit = prefix.IndexOf("(2)", StringComparison.Ordinal);
        string middle = prefix[(split + 3)..sideSplit];
        string tail = prefix[(sideSplit + 3)..];

        var defaultColor = Color.LightGray;
        context.AddLocalChat(new ChatText([
            new(defaultColor, head),
            new(Color.Lerp(area.TitleBaseColor, defaultColor, 0.5f), mapName),
            new(defaultColor, middle),
            new(Color.Lerp(area.TitleAccentColor, defaultColor, 0.8f), side),
            new(defaultColor, tail),
        ]));

        return null;
    }

    private static string? Here(Context context)
    {
        var miaoNetContext = context.MiaoNetContext;
        var state = miaoNetContext.ClientState!;
        if (!HereCommandScope.TryParse(context.Segments[0], out HereCommandScope.Type scope))
            return Dialog.Get("miaonet_commands_here_invalid_scope");

        IEnumerable<OnlinePlayer> players = state.SelfChannel.Players.Append(state.Self)
            .Where(player => player.Location.IsInMap);
        players = scope switch
        {
            HereCommandScope.Type.View when Engine.Scene is Level level => players.Where(player =>
                player.Location.Map == state.Self.Location.Map
                && player.State != null
                && level.InsideCamera(player.State.Position + new Vector2(4f, 5.5f))),
            HereCommandScope.Type.Room => players.Where(player =>
                player.Location.Map == state.Self.Location.Map
                && player.Location.Room == state.Self.Location.Room),
            HereCommandScope.Type.Map => players.Where(player => player.Location.Map == state.Self.Location.Map),
            _ => players.Where(_ => false)
        };

        context.AddLocalChat(MiaoNetChatText.CreateHereResult(scope, players.ToArray(), state.ShowAvatar));
        return null;
    }

    private static string? Watch(Context context)
    {
        string? error = GetSameChannelPlayer(context, context.Segments[0], out OnlinePlayer? player);
        if (error is not null)
            return error;

        error = EnsurePlayerInExistedMap(context, player!, out AreaData? othersArea);
        if (error is not null)
            return error;

        var self = context.MiaoNetContext.ClientState!.Self;
        if (self.Location.Map != player!.Location.Map)
        {
            string m = PFormat.Format(Dialog.Get("miaonet_commands_watch_not_same_map"), player!.Info.Name, Dialog.Get(othersArea!.Name));
            return m;
        }

        context.MiaoNetContext.MainComponent.StartWatching(player!);
        context.TipMessage(PFormat.Format(Dialog.Get("miaonet_commands_watch_watching"), player!.Info.Name));

        return null;
    }

    private static string? Unwatch(Context context)
    {
        var player = context.MiaoNetContext.MainComponent.StopWatching();
        if (player is null)
        {
            return Dialog.Get("miaonet_commands_unwatch_none_unwatched");
        }
        else
        {
            string msg = PFormat.Format(Dialog.Get("miaonet_commands_unwatch_unwatched"), player.Info.Name);
            context.TipMessage(msg);
        }

        return null;
    }

    private static string? ChatType(Context context)
    {
        string name = context.Segments[0];
        var state = context.MiaoNetContext.ClientState;
        if (state is not null && state.TryGetSendableChatChannel(name, out var channel))
        {
            context.MiaoNetContext.ChatComponent.SetSendChannel(channel.ID);
            string msg = PFormat.Format(Dialog.Get("miaonet_commands_chat_chat_channel_switched"), channel.DisplayName);
            context.AddLocalChat(MiaoNetChatText.CreateCommandTip(msg));
            return null;
        }
        return PFormat.Format(Dialog.Get("miaonet_commands_chat_chat_channel_type_not_found"), name);
    }

    private static string? Channel(Context context)
    {
        string channelName = context.Segments[0];
        // client side validation
        if (!NameValidator.IsValid(channelName))
            return PFormat.Format(Dialog.Get("miaonet_commands_channel_invalid_channel_name"), channelName);
        // the name is resolved server-side
        context.QueuePacket(new PacketPlayerChannelMove(channelName));
        return null;
    }

    private static string? ModShare(Context context)
    {
        ModShareManager manager = context.MiaoNetContext.ModShareManager;
        if (!manager.TargetPlayerID.HasValue)
            return Dialog.Get("miaonet_commands_mod_share_no_target");

        context.Request(new PacketModShareRequest(
            manager.TargetPlayerID.Value,
            manager.TargetMap,
            GameLanguage.GetLanguageCode(Dialog.Language.Id)
        ), OnCompleted);

        void OnCompleted(RequestResult<PacketModShareResponse> result)
        {
            if (result.Kind is RequestResultKind.ConnectionEnded)
                return;
            if (!result.TryGetResponse(out var response))
            {
                context.TipErrorMessage(Dialog.Get(RequestFailureReasonKey(result.Kind)));
                return;
            }

            switch (response.Status)
            {
            case PacketModShareResponse.Result.Success:
                manager.AddRecommendation(response.ModID, response.ModName, response.ModVersion);
                context.TipMessage(Dialog.Get("miaonet_commands_mod_share_queued"));
                break;
            case PacketModShareResponse.Result.NoSuchPlayer:
            case PacketModShareResponse.Result.NotInMap:
            case PacketModShareResponse.Result.MapChanged:
                context.TipErrorMessage(Dialog.Get("miaonet_commands_mod_share_target_invalid"));
                break;
            case PacketModShareResponse.Result.NoModInfo:
                context.TipErrorMessage(Dialog.Get("miaonet_commands_mod_share_no_info"));
                break;
            case PacketModShareResponse.Result.OtherDoesNotRespond:
                context.TipErrorMessage(Dialog.Get("miaonet_commands_mod_share_no_response"));
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(response.Status), response.Status, null);
            }
        }

        return null;
    }

    #region helpers

    private static string? GetSameChannelPlayer(Context context, string playerName, out OnlinePlayer? player, bool allowSelf = false)
    {
        player = null;
        var clientState = context.MiaoNetContext.ClientState!;
        var foundPlayer = clientState.SelfChannel.Players
            .FirstOrDefault(p => p.Info.Name == playerName);
        if (foundPlayer is null)
        {
            if (clientState.Self.Info.Name == playerName)
            {
                if (!allowSelf)
                    return PFormat.Format(PlayerIsSelf, clientState.Self.Info.Name);
                player = clientState.Self;
                return null;
            }
            return PFormat.Format(PlayerNotFound, playerName);
        }

        player = foundPlayer;
        return null;
    }

    private static string? GetGlobalPlayer(Context context, string playerName, out OnlinePlayer? player, bool allowSelf = false)
    {
        player = null;
        var clientState = context.MiaoNetContext.ClientState!;
        var foundPair = clientState.Players
            .FirstOrDefault(p => p.Value.Info.Name == playerName);
        // foundPair.Value can be null here (default value)
        if (foundPair.Value is null)
        {
            if (clientState.Self.Info.Name == playerName)
            {
                if (!allowSelf)
                    return PFormat.Format(PlayerIsSelf, clientState.Self.Info.Name);
                player = clientState.Self;
                return null;
            }
            return PFormat.Format(PlayerNotFound, playerName);
        }
        player = foundPair.Value;
        return null;
    }

    private static string? EnsurePlayerInExistedMap(Context context, OnlinePlayer player, out AreaData? othersArea)
    {
        othersArea = null;

        PlayerLocation loc = player.Location;
        if (!loc.IsInMap)
            return PFormat.Format(PlayerNotInMap, player.Info.Name);

        bool liveMode = MiaoNetModule.Settings.LiveMode;
        var area = AreaData.Get(loc.Map.Sid);
        if (area is null || area.Mode.Length <= (int)loc.Map.AreaMode)
        {
            context.MiaoNetContext.ModShareManager.Remember(player);
            return PFormat.Format(Dialog.Get("miaonet_command_status_player_map_missing"), player.Info.Name);
        }

        othersArea = area;
        return null;
    }

    private static bool IsPlayerInExistedMap(OnlinePlayer player)
    {
        PlayerLocation loc = player.Location;
        if (!loc.IsInMap)
            return false;

        var area = AreaData.Get(loc.Map.Sid);
        if (area is null || area.Mode.Length <= (int)loc.Map.AreaMode)
            return false;

        return true;
    }

    private static string? GetRandomNotSelfPlayer(Context context, out OnlinePlayer? player)
    {
        player = null;
        var clientState = context.MiaoNetContext.ClientState!;
        var candidates = clientState.SelfChannel.Players
            .Where(p => IsPlayerInExistedMap(p)) // Teleportable
            .Where(p => !p.GlobalFlags.HasFlag(PlayerGlobalFlags.TakingGolden)) // Not taking golden
            .ToList();

        if (candidates.Count == 0)
            return PFormat.Format(NoAvailablePlayer);

        int index = Random.Shared.Next(candidates.Count);
        player = candidates[index];
        return null;
    }

    private static bool TryConsumeTeleport(Context context)
        => context.MiaoNetContext.MainComponent.TryConsumeTeleport();

    #endregion

#pragma warning restore CA1305
}
