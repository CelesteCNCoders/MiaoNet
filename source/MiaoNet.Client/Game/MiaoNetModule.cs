// Extend dash freeze frames while testing their remote presentation.
// #define FREEZE_FRAME_TEST

using System.Diagnostics;
using FMOD.Studio;
using MiaoNet.Shared;
using Microsoft.Xna.Framework.Graphics;
using Mono.Cecil.Cil;
using MonoMod.Cil;
using MonoMod.ModInterop;
using MonoMod.RuntimeDetour;
using MonoMod.Utils;

namespace Celeste.Mod.MiaoNet;

public sealed class MiaoNetModule : EverestModule
{
    private MiaoNetContext? miaoNetContext;

    private static bool seenOverworld;

    public static MiaoNetModule Instance { get; private set; } = null!;

    public override Type SettingsType => typeof(MiaoNetModuleSettings);
    public static MiaoNetModuleSettings Settings => (MiaoNetModuleSettings)Instance._Settings;

    private static readonly DetourConfig RootConfig = new("MiaoNet");
    private static readonly DetourConfig RootBeforeAllConfig = new("MiaoNet.BeforeAll", before: ["*"]);

    public MiaoNetContext MiaoNetContext => miaoNetContext ??= new();

    // TODO this is ugly
    public static Vector2? NextPlayerSpawnPosition { get; set; }

    // forceFullChange: the player may re-enter a map so we have to re-send full state
    public delegate void PlayerLocationChangedHandler(PlayerLocation location, bool forceFullChange);
    public static event PlayerLocationChangedHandler? PlayerLocationChanged;

    public delegate void PlayerSoundPlayedHandler(string sound, string? param, float value);
    public static event PlayerSoundPlayedHandler? PlayerSoundPlayed;

    public delegate void PlayerDashTrailAddedHandler(Vector2 position, Vector2 scale, Color color);
    public static event PlayerDashTrailAddedHandler? PlayerDashTrailAdded;

    public delegate void PlayerDiedHandler(Player player, Vector2 direction);
    public static event PlayerDiedHandler? PlayerDied;

    public delegate void PreviewPlayerRespawnHandler(Player player, Level level, bool fromSL);
    public static event PreviewPlayerRespawnHandler? PreviewPlayerRespawn;

    public MiaoNetModule()
    {
    }

    public override void Load()
    {
        Instance = this;
        Logger.SetLogLevel(LT.MiaoNetSync, LogLevel.Error);
#if DEBUG
        Logger.SetLogLevel(LT.MiaoNetAvatar, LogLevel.Verbose);
        // TODO prevent those warnings server-side
        Logger.SetLogLevel(LT.MiaoNet, LogLevel.Verbose);
        Logger.SetLogLevel(LT.MiaoNetRC, LogLevel.Verbose);
        Logger.SetLogLevel(LT.MiaoNetSync, LogLevel.Verbose);
        Logger.SetLogLevel(LT.MiaoNetConnection, LogLevel.Verbose);
        Logger.SetLogLevel(LT.MiaoNetPacketReading, LogLevel.Verbose);
        Logger.SetLogLevel(LT.MiaoNetEmoteComponent, LogLevel.Verbose);
        Logger.SetLogLevel(LT.MiaoNetEmoteData, LogLevel.Verbose);
#endif
        using (new DetourConfigContext(RootConfig).Use())
        {
            Everest.Events.Level.OnCreatePauseMenuButtons += Level_OnCreatePauseMenuButtons;
            IL.Monocle.Engine.Update += Engine_Update;
            On.Monocle.Engine.Update += Engine_UpdateAfter;
            IL.Monocle.Engine.RenderCore += Engine_RenderCore;
#if FREEZE_FRAME_TEST
            IL.Celeste.Player.DashBegin += Player_DashBegin;
            IL.Celeste.Player.RedDashBegin += Player_RedDashBegin;
#endif
            Everest.Events.Level.OnExit += Level_OnExit;
            Everest.Events.Level.OnLoadLevel += Level_OnLoadLevel;
            IL.Celeste.Level.Update += Level_Update;
            SpriteIDTracker.Load();
            IL.Celeste.Leader.GainFollower += Leader_GainFollower;
            On.Celeste.Overworld.Begin += Overworld_Begin;
            On.Celeste.Player.Added += Player_Added;
            Everest.Events.LevelLoader.OnLoadingThread += LevelLoader_OnLoadingThread;
            On.Celeste.Player.Play += Player_Play;
            On.Celeste.TrailManager.Add_Vector2_Image_PlayerHair_Vector2_Color_int_float_bool_bool += TrailManager_Add;
            On.Celeste.PlayerCollider.Check += PlayerCollider_Check;
            On.Celeste.Player.TransitionTo += Player_TransitionTo;
            IL.Celeste.LanguageSelectUI.SetNextLanguage += LanguageSelectUI_SetNextLanguage;
        }
        using (new DetourConfigContext(RootBeforeAllConfig).Use())
        {
            On.Celeste.PlayerSprite.ctor += PlayerSprite_ctor;
            On.Celeste.Player.Die += Player_Die;
        }

        SpeedrunToolCompat.Load();
        BitsboltsCompat.Load();
        typeof(CollabUtils2Interop).ModInterop();
        typeof(ExtendedVariantInterop).ModInterop();

#if DEBUG
        Engine.Instance.IsMouseVisible = true;
        if (GFX.Loaded && Engine.Scene is Level or AssetReloadHelper)
        {
            Celeste.Instance.Components.Add(new DelayedConnectComponent(Celeste.Instance, TimeSpan.FromMilliseconds(500)));
        }
#endif
    }

    public override void Unload()
    {
        miaoNetContext?.Disconnect();
        ClientRC.Stop();
        Everest.Events.Level.OnCreatePauseMenuButtons -= Level_OnCreatePauseMenuButtons;
        IL.Monocle.Engine.Update -= Engine_Update;
        On.Monocle.Engine.Update -= Engine_UpdateAfter;
        IL.Monocle.Engine.RenderCore -= Engine_RenderCore;
#if FREEZE_FRAME_TEST
        IL.Celeste.Player.DashBegin -= Player_DashBegin;
        IL.Celeste.Player.RedDashBegin -= Player_RedDashBegin;
#endif
        Everest.Events.Level.OnExit -= Level_OnExit;
        Everest.Events.Level.OnLoadLevel -= Level_OnLoadLevel;
        IL.Celeste.Level.Update -= Level_Update;
        SpriteIDTracker.Unload();
        IL.Celeste.Leader.GainFollower -= Leader_GainFollower;
        On.Celeste.Overworld.Begin -= Overworld_Begin;
        On.Celeste.Player.Added -= Player_Added;
        Everest.Events.LevelLoader.OnLoadingThread -= LevelLoader_OnLoadingThread;
        On.Celeste.Player.Play -= Player_Play;
        On.Celeste.TrailManager.Add_Vector2_Image_PlayerHair_Vector2_Color_int_float_bool_bool -= TrailManager_Add;
        On.Celeste.Player.Die -= Player_Die;
        On.Celeste.PlayerCollider.Check -= PlayerCollider_Check;
        On.Celeste.Player.TransitionTo -= Player_TransitionTo;
        IL.Celeste.LanguageSelectUI.SetNextLanguage -= LanguageSelectUI_SetNextLanguage;

        On.Celeste.PlayerSprite.ctor -= PlayerSprite_ctor;

        SpeedrunToolCompat.Unload();
        BitsboltsCompat.Unload();
    }

    public override void LoadContent(bool firstLoad)
    {
        base.LoadContent(firstLoad);
        MiaoNetGraphics.LoadContent();
    }

    public override void OnInputInitialize()
    {
        foreach (var item in Settings.GetButtonBindings())
            InitializeButton(item);

        static void InitializeButton(ButtonBinding buttonBinding)
        {
            buttonBinding.Button = new VirtualButton(buttonBinding.Binding, Input.Gamepad, 0.08f, 0.2f);
            buttonBinding.Button.AutoConsumeBuffer = true;
        }
    }

    public override void OnInputDeregister()
    {
        foreach (var item in Settings.GetButtonBindings())
            item.Button?.Deregister();
    }

    public override void LoadSettings()
    {
        base.LoadSettings();
        try
        {
            LoadEmotes();
        }
        catch (Exception e)
        {
            Logger.Error(LT.MiaoNet, "Error occurred while loading extra settings.");
            Logger.LogDetailed(e);
        }
    }

    public override void SaveSettings()
    {
        base.SaveSettings();
        try
        {
            SaveEmotes();
        }
        catch (Exception e)
        {
            Logger.Error(LT.MiaoNet, "Error occurred while saving extra settings.");
            Logger.LogDetailed(e);
        }
    }

    public void LoadEmotes()
    {
        string path = GetEmotesFilePath();
        if (!File.Exists(path))
            return;
        ((MiaoNetModuleSettings)_Settings).Emotes = new(File.ReadAllLines(path));
    }

    private void SaveEmotes()
    {
        File.WriteAllLines(GetEmotesFilePath(), ((MiaoNetModuleSettings)_Settings).Emotes);
    }

    private static string GetEmotesFilePath()
        => Path.Combine(Everest.PathSettings, "MiaoNet-Emotes.txt");

    public void OpenEmotesFile()
    {
        string path = GetEmotesFilePath();
        if (!File.Exists(path))
            SaveEmotes();
        Process.Start(new ProcessStartInfo
        {
            FileName = path,
            UseShellExecute = true
        });
    }

    private static void UpdateGhostHairs(Scene? scene)
    {
        if (scene is not Level level)
            return;

        foreach (MiaoNetGhost.GhostHair hair in level.Tracker.GetComponents<MiaoNetGhost.GhostHair>().Cast<MiaoNetGhost.GhostHair>())
            hair.AltAfterUpdate();
    }

    private static void UpdateMiaoNetEntities(Scene? scene)
    {
        if (scene is null)
            return;

        foreach (MiaoNetEntity entity in scene.Tracker.GetEntities<MiaoNetEntity>().Cast<MiaoNetEntity>())
            entity.Update();
    }

    // do not dispose schinese textures
    private static void LanguageSelectUI_SetNextLanguage(ILContext il)
    {
        VariableDefinition vdSChineseLang = new VariableDefinition(il.Import(typeof(Language)));
        il.Body.Variables.Add(vdSChineseLang);
        ILCursor cur = new(il);

        cur.GotoNext(
            MoveType.After,
            ins => ins.MatchLdsfld("Celeste.Dialog", "Languages"),
            ins => ins.MatchLdstr("english"),
            ins => ins.MatchCallvirt<Dictionary<string, Language>>("get_Item"),
            ins => ins.MatchStloc1()
        );
        cur.EmitDelegate(static () => Dialog.Languages["schinese"]);
        cur.EmitStloc(vdSChineseLang);
        cur.GotoNext(MoveType.Before, ins => ins.MatchBrfalse(out _));
        cur.EmitLdloc0();
        cur.EmitLdloc(vdSChineseLang);
        cur.EmitDelegate(static (Language lang, Language langZhs) => lang.FontFace != langZhs.FontFace);
        cur.EmitAnd();
    }

    private static void Leader_GainFollower(ILContext il)
    {
        ILCursor cur = new(il);
        cur.EmitLdarg0();
        cur.EmitLdarg1();
        cur.EmitDelegate(static (Leader leader, Follower follower) =>
        {
            if (leader.Entity is Player && follower.Entity is Strawberry { Golden: true })
            {
                var ctx = Instance.miaoNetContext;
                if (ctx is not null && ctx.HasConnection && Settings.PlayerInteractions)
                {
                    ctx.ChatComponent.AddLocalChat(
                        MiaoNetChatText.CreateCommandTip(Dialog.Get("miaonet_interactions_off_on_collecting_golden"))
                    );
                    Settings.PlayerInteractions = false;
                }
            }
        });
    }

    private static void PlayerSprite_ctor(On.Celeste.PlayerSprite.orig_ctor orig, PlayerSprite self, PlayerSpriteMode mode)
    {
        // CelesteNet do this, same for us for compatibility
        orig(self, mode & (PlayerSpriteMode)~(1 << 31));
    }

    private static void Player_Added(On.Celeste.Player.orig_Added orig, Player self, Scene scene)
    {
        PreviewPlayerRespawn?.Invoke(self, (Level)scene, false);
        orig(self, scene);
        if (NextPlayerSpawnPosition.HasValue)
        {
            self.Position = NextPlayerSpawnPosition.Value;
            NextPlayerSpawnPosition = null;
        }
    }

    private static EventInstance Player_Play(On.Celeste.Player.orig_Play orig, Player self, string sound, string? param, float value)
    {
        PlayerSoundPlayed?.Invoke(sound, param, value);
        return orig(self, sound, param, value);
    }

    private static TrailManager.Snapshot TrailManager_Add(
        On.Celeste.TrailManager.orig_Add_Vector2_Image_PlayerHair_Vector2_Color_int_float_bool_bool orig,
        Vector2 position, Image sprite, PlayerHair hair, Vector2 scale, Color color, int depth, float duration,
        bool frozenUpdate, bool useRawDeltaTime
    )
    {
        if (hair?.Entity is Player)
            PlayerDashTrailAdded?.Invoke(position, scale, color);
        return orig(position, sprite, hair, scale, color, depth, duration, frozenUpdate, useRawDeltaTime);
    }

    private static bool PlayerCollider_Check(On.Celeste.PlayerCollider.orig_Check orig, PlayerCollider self, Player player)
    {
        if (Instance.miaoNetContext?.MainComponent is { HeldByOthers: true } or { Watching: true })
            return false;
        return orig(self, player);
    }

    private static bool Player_TransitionTo(On.Celeste.Player.orig_TransitionTo orig, Player self, Vector2 target, Vector2 direction)
    {
        if (Instance.miaoNetContext?.MainComponent is { HeldByOthers: true } or { Watching: true })
            return true;
        return orig(self, target, direction);
    }

    public override void CreateModMenuSection(TextMenu menu, bool inGame, EventInstance snapshot)
        => MenuMiaoNetOptions.BuildMenu(menu, inGame);

    private static void Engine_Update(ILContext il)
    {
        ILCursor cur = new(il);

        // update components
        cur.GotoNext(MoveType.After, ins => ins.MatchCall("Monocle.MInput", "Update"));
        cur.EmitDelegate(static () => Instance.miaoNetContext?.Update());
        cur.EmitDelegate(static () =>
        {
            // DashAssistFreeze skips Scene.Update, so update MiaoNetEntity manually
            if (Engine.DashAssistFreeze)
                UpdateMiaoNetEntities(Engine.Scene);
        });

        // update entities even in freeze frames
        cur.GotoNext(MoveType.After, ins => ins.MatchStsfld<Engine>("FreezeTimer"));
        cur.EmitLdarg0();
        cur.EmitDelegate(static (Engine engine) => UpdateMiaoNetEntities(engine.scene));

        cur.GotoNext(MoveType.After, ins => ins.MatchCall<Game>("Update"));
        cur.EmitDelegate(static () =>
        {
            var ctx = Instance.miaoNetContext;
            if (ctx is not null && ctx.ChatComponent.Active)
                Engine.Commands.Open = false;
        });
    }

    private static void Engine_UpdateAfter(On.Monocle.Engine.orig_Update orig, Engine self, GameTime gameTime)
    {
        orig(self, gameTime);
        UpdateGhostHairs(Engine.Scene);
    }

    private static void Engine_RenderCore(ILContext il)
    {
        ILCursor cur = new(il);

        cur.GotoNext(ins => ins.MatchRet());
        cur.EmitDelegate(static () => Instance.miaoNetContext?.Render());
    }

#if FREEZE_FRAME_TEST
    private static void Player_DashBegin(ILContext il)
    {
        ScalePlayerDashFreeze(il);
    }

    private static void Player_RedDashBegin(ILContext il)
    {
        ScalePlayerDashFreeze(il);
    }

    private static void ScalePlayerDashFreeze(ILContext il)
    {
        ILCursor cur = new(il);
        cur.GotoNext(MoveType.Before, ins => ins.MatchCall("Celeste.Celeste", "Freeze"));
        cur.EmitDelegate(static (float duration) => duration * 10f);
    }
#endif

    private static void Level_Update(ILContext il)
    {
        // TODO will there be a mod that opens debug map else where?
        ILCursor cur = new(il);
        cur.GotoNext(MoveType.After,
            ins => ins.MatchLdarg0(),
            ins => ins.MatchLdfld<Level>(nameof(Level.Session)),
            ins => ins.MatchLdfld<Session>(nameof(Session.Area)),
            ins => ins.MatchLdcI4(1),
            ins => ins.MatchNewobj<Editor.MapEditor>(),
            ins => ins.MatchCall<Engine>($"set_{nameof(Engine.Scene)}")
        );
        cur.EmitLdarg0();
        cur.EmitDelegate(
            static (Level level) => PlayerLocationChanged?.Invoke(
                new PlayerLocation(level.Session.Area, string.Empty),
                false
            )
        );
    }

    private static void Level_OnLoadLevel(Level level, Player.IntroTypes playerIntro, bool isFromLoader)
        => PlayerLocationChanged?.Invoke(PlayerLocation.FetchFrom(level.Session), isFromLoader);

    private static void LevelLoader_OnLoadingThread(Level level)
    {
        level.Add(new GhostRenderLayerEntity(isHigh: false));
        level.Add(new GhostRenderLayerEntity(isHigh: true));
        level.Add(new GhostHudRenderLayerEntity());
    }

    private static void Overworld_Begin(On.Celeste.Overworld.orig_Begin orig, Overworld self)
    {
        orig(self);
        // TODO any other places to do these?
        {
            // Collab Utils2 will begin an overworld in level
            if (self.Current.GetType().Assembly.GetName().Name == "CollabUtils2")
                return;

            // critical screen may bring us back to here
            PlayerLocationChanged?.Invoke(PlayerLocation.Empty, true);
            // also reset last teleported location
            Instance.miaoNetContext?.MainComponent.LastLocationBeforeTeleport = (null, null, 0);
        }
        if (!seenOverworld)
        {
            seenOverworld = true;
            EverestModule? cnet = Everest.Modules.FirstOrDefault(m => m.Metadata.Name == "CelesteNet.Client");
            EverestModule? mnet = Everest.Modules.FirstOrDefault(m => m.Metadata.Name == "Miao.CelesteNet.Client");
            if (cnet is not null || mnet is not null)
            {
                var u = self.GetUI<OuiConflict>();
                u.VersionMiaoNet = Instance.Metadata.VersionString;
                u.VersionCelesteNet = (mnet ?? cnet)!.Metadata.VersionString;
                self.Goto<OuiConflict>();
                return;
            }
            if (Settings.ConnectOnGameStart)
            {
                Celeste.Instance.Components.Add(new DelayedConnectComponent(Celeste.Instance, TimeSpan.FromSeconds(4)));
            }
        }
    }

    private static void Level_OnExit(Level level, LevelExit exit, LevelExit.Mode mode, Session session, HiresSnow snow)
    {
        if (mode is LevelExit.Mode.GoldenBerryRestart or LevelExit.Mode.Restart)
            return;
        PlayerLocationChanged?.Invoke(PlayerLocation.Empty, true);
    }

    private static PlayerDeadBody? Player_Die(On.Celeste.Player.orig_Die orig, Player self, Vector2 direction, bool evenIfInvincible, bool registerDeathInStats)
    {
        if (Instance.miaoNetContext?.MainComponent is { Watching: true })
            return null;

        var body = orig(self, direction, evenIfInvincible, registerDeathInStats);
        if (body is not null)
        {
            PlayerDied?.Invoke(self, direction);
        }
        return body;
    }

    public static void OnLoadState(Level level)
    {
        PlayerLocationChanged?.Invoke(PlayerLocation.FetchFrom(level.Session), false);
        PreviewPlayerRespawn?.Invoke(level.Tracker.GetEntity<Player>(), level, true);
    }

    private static void Level_OnCreatePauseMenuButtons(Level level, TextMenu menu, bool minimal)
    {
        if (!Core.CoreModule.Settings.ShowModOptionsInGame)
            return;

        // this is ugly but mods like extvar or cu2 did this, same for us...
        int menuOptionsIndex = menu.Items.FindIndex(item =>
            item.GetType() == typeof(TextMenu.Button)
            && ((TextMenu.Button)item).Label == Dialog.Get("menu_pause_options")
        );

        // not found, just don't add it
        if (menuOptionsIndex == -1)
            return;

        // generate our options menu
        TextMenu.Item item = new TextMenu.Button(Dialog.Get("miaonet_menu_options"));
        item.Pressed(() =>
        {
            menu.RemoveSelf();
            level.PauseMainMenuOpen = false;
            int returnIndex = menu.IndexOf(item);

            level.Paused = true;
            bool oldAllowHudHide = level.AllowHudHide;
            level.AllowHudHide = false;
            TextMenu options = new TextMenu();
            MenuMiaoNetOptions.BuildHeader(options);
            MenuMiaoNetOptions.BuildMenu(options, true);
            options.OnESC = options.OnCancel = () =>
            {
                Audio.Play(SFX.ui_main_button_back);
                level.AllowHudHide = oldAllowHudHide;
                level.Pause(returnIndex, minimal);
                options.Close();
                Instance.SaveSettings();
            };
            options.OnPause = () =>
            {
                Audio.Play(SFX.ui_main_button_back);
                level.AllowHudHide = oldAllowHudHide;
                level.Paused = false;
                options.Close();
                Instance.SaveSettings();
            };
            level.Add(options);
        });

        // insert right after it
        menu.Insert(menuOptionsIndex + 1, item);
    }
}
