using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using MiaoNet.Shared;
using Microsoft.Xna.Framework.Input;
using YamlDotNet.Serialization;

namespace Celeste.Mod.MiaoNet;

// note: menus for this settings are all created and handled manually
// so all everest attributes will have no effect
// check MenuMiaoNetOptions for more details
public sealed class MiaoNetModuleSettings : EverestModuleSettings,
    INotifySettingsChanged<MiaoNetModuleSettings>
{
    public event SettingsChangedEventHandler<MiaoNetModuleSettings>? SettingsChanged;

    #region Login State

#if USE_CELEMIAO_AUTH

    [YamlIgnore]
    public byte[]? TokenData { get; set; }

    // for serializer, byte[] will be serialized into an array of numbers in yaml
    public string? TokenDataEncoded
    {
        get => TokenData is null ? null : Convert.ToBase64String(TokenData);
        set => TokenData = value is null ? null : Convert.FromBase64String(value);
    }

    public string? LastName { get; set; }

#else

    public string? Name { get; set; }

    public string? Prefix { get; set; }

    public string? Color { get; set; }

    public string? AvatarUrl { get; set; }

#endif

    #endregion

    #region Connection

    public bool ConnectOnGameStart { get; set; }

    // This should be a temporary option
    [YamlIgnore]
    public bool IgnoreCertRevocationStatus { get; set; }

    #endregion

    #region Visuals

    public bool ShowAvatar { get; set; } = true;

    public bool ShowOwnName { get; set; } = true;

    public bool PlayerLight { get; set; } = false;

    #region UI

    public int PlayerListUIScale
    {
        get;
        set { field = value; NotifySettingsChanged(SettingsCategory.VisualsUI); }
    } = 6;

    public int ChatUIScale
    {
        get;
        set { field = value; NotifySettingsChanged(SettingsCategory.VisualsUI); }
    } = 6;

    public int ChatMessagePadding
    {
        get;
        set { field = value; NotifySettingsChanged(SettingsCategory.VisualsUI); }
    } = 4;

    public int ChatBackgroundOpacity
    {
        get;
        set { field = value; NotifySettingsChanged(SettingsCategory.VisualsUI); }
    } = 8;

    public int ChatTextOpacity
    {
        get;
        set { field = value; NotifySettingsChanged(SettingsCategory.VisualsUI); }
    } = 10;

    public int ChatDisplayDuration
    {
        get;
        set { field = value; NotifySettingsChanged(SettingsCategory.VisualsUI); }
    } = 8;

    public int IdleChatHeight
    {
        get;
        set { field = value; NotifySettingsChanged(SettingsCategory.VisualsUI); }
    } = 4;

    public int ActiveChatHeight
    {
        get;
        set { field = value; NotifySettingsChanged(SettingsCategory.VisualsUI); }
    } = 8;

    // repeating messages within the window sharing the same fold key collapse into one line with a counter
    public bool MessageFolding
    {
        get;
        set { field = value; NotifySettingsChanged(SettingsCategory.VisualsUI); }
    }

    // whether the fold counter animates; off for a plain static label
    public bool FancyFoldCounter
    {
        get;
        set { field = value; NotifySettingsChanged(SettingsCategory.VisualsUI); }
    } = true;

    public int FoldWindowSeconds
    {
        get;
        set { field = Math.Clamp(value, 1, 60); NotifySettingsChanged(SettingsCategory.VisualsUI); }
    } = 10;

    #endregion

    public int PlayerOpacity { get; set; } = 8;

    public int PlayerNameOpacity { get; set; } = 8;

    public int OffScreenPlayerNameOpacity { get; set; } = 4;

    public int SelfNameOpacity { get; set; } = 8;

    public bool DistanceBasedOpacity { get; set; } = false;

    public int MinPlayerOpacityMultiplier { get; set; } = 2;

    public int EmoteOpacity { get; set; } = 10;

    public JumpthruType GroupPhotoPlatformType { get; set; } = JumpthruType.Dream;

    public SyncMode FollowersSyncMode { get; set; } = SyncMode.Both;

    public ClipType PlayerListMapNameClipType
    {
        get;
        set { field = value; NotifySettingsChanged(SettingsCategory.PlayerList); }
    } = ClipType.None;

    #region Calculated

    [YamlIgnore] public float PlayerListUIScaleValue => GetPowSmoothScaleValue(PlayerListUIScale);

    [YamlIgnore] public float ChatUIScaleValue => GetPowSmoothScaleValue(ChatUIScale);

    [YamlIgnore] public float PlayerOpacityValue => PlayerOpacity / 10f;

    [YamlIgnore] public float PlayerNameOpacityValue => PlayerNameOpacity / 10f;

    [YamlIgnore] public float SelfNameOpacityValue => SelfNameOpacity / 10f;

    [YamlIgnore] public float MinPlayerOpacityValue => MinPlayerOpacityMultiplier / 10f;

    [YamlIgnore] public float EmoteOpacityValue => EmoteOpacity / 10f;

    [YamlIgnore] public float ChatBackgroundOpacityValue => ChatBackgroundOpacity / 10f;

    [YamlIgnore] public float ChatTextOpacityValue => ChatTextOpacity / 10f;

    [YamlIgnore] public float IdleChatHeightValue => IdleChatHeight / 10f;

    [YamlIgnore] public float ActiveChatHeightValue => ActiveChatHeight / 10f;

    [YamlIgnore] public float OffScreenPlayerNameOpacityValue => OffScreenPlayerNameOpacity / 10f;

    #endregion

    #endregion

    #region Audio

    public SyncMode PlayerAudioSyncMode { get; set; } = SyncMode.Both;

    public int PlayerAudioVolume { get; set; } = 5;

    [YamlIgnore] public float PlayerAudioVolumeValue => PlayerAudioVolume / 10f;

    #endregion

    #region Interactions

    public bool PlayerInteractions { get; set; } = true;

    [YamlIgnore]
    public bool LiveMode { get; set; }

    [YamlIgnore]
    public bool Fireworks { get; set; } = true;

    public bool UseMouseInEmoteEditor { get; set; }

    // An explicitly empty list must also take precedence over legacy emotes.
    internal bool HasExplicitEmoteEntries { get; private set; }

    public List<EmoteSettings> EmoteEntries
    {
        get;
        set
        {
            field = value ?? [];
            HasExplicitEmoteEntries = true;
        }
    } = CreateDefaultEmotes();

    internal MiaoNetModuleSettings WithEmoteEntries(List<EmoteSettings> entries)
    {
        var copy = (MiaoNetModuleSettings)MemberwiseClone();
        copy.EmoteEntries = entries;
        return copy;
    }

    // Write-only properties let YamlDotNet read legacy lists without emitting them.
    private List<string>? legacyEmotes;
    private List<ButtonBinding>? legacyButtons;
    public List<string> Emotes { set => legacyEmotes = value ?? []; }
    public List<ButtonBinding> EmoteButtons { set => legacyButtons = value ?? []; }

    internal bool MigrateEmotes(string[]? file)
    {
        if (file is null && legacyEmotes is null && legacyButtons is null)
            return false;
        IEnumerable<string> contents = file is not null ? file : legacyEmotes ?? EmoteEntries.Select(e => e.Content);
        var buttons = legacyButtons ?? (legacyEmotes is null ? EmoteEntries.Select(e => e.Button).ToList() : []);
        EmoteEntries = contents.Select((content, i) => EmoteSettings.FromLegacy(content ?? "", buttons.ElementAtOrDefault(i))).ToList();
        legacyEmotes = null;
        legacyButtons = null;
        return true;
    }

    #endregion

    #region Behaviours

    public ButtonMode PlayerListButtonMode { get; set; }

    public bool EnableEmoteWheel { get; set; } = true;

    public bool TeleportTempSave { get; set; } = true;

    public TeleportBehaviour TeleportBehaviour { get; set; } = TeleportBehaviour.WithSession;

    public bool PlayerPresenceMessages { get; set; } = true;

    public NewMessageShowingMode NewMessagesShowing
    {
        get;
        set
        {
            field = value;
            NotifySettingsChanged(SettingsCategory.VisualsUI);
        }
    } = NewMessageShowingMode.ShowAll;

    public Dictionary<string, bool> ChatChannelGlobalFilters
    {
        get => field ??= [];
        set;
    } = [];

    #endregion

    #region Button Bindings

    public ButtonBinding ChatButton { get; set; }

    public ButtonBinding ChatCommandButton { get; set; }

    public ButtonBinding ChatTabFocusButton { get; set; }

    public ButtonBinding PlayerListButton { get; set; }

    public ButtonBinding CreateFireworksButton { get; set; }

    public ButtonBinding PlayerListScrollUp { get; set; }

    public ButtonBinding PlayerListScrollDown { get; set; }

    public ButtonBinding EmoteWheelSendEmote { get; set; }

    #endregion

    #region 

    public bool TippedTeleport { get; set; }

    [YamlIgnore] public bool GroupPhotoMode { get; set; }

    #endregion

    public MiaoNetModuleSettings()
    {
        ResetKeyBindings();
    }

    [MemberNotNull(
        nameof(ChatButton),
        nameof(ChatCommandButton),
        nameof(ChatTabFocusButton),
        nameof(PlayerListButton),
        nameof(CreateFireworksButton),
        nameof(PlayerListScrollUp),
        nameof(PlayerListScrollDown),
        nameof(EmoteWheelSendEmote)
    )]
    public void ResetKeyBindings()
    {
        ChatButton = new(0, Keys.T);
        ChatCommandButton = new(0, 0);
        ChatTabFocusButton = new(0, Keys.F2);
        PlayerListButton = new(0, Keys.Tab);
        CreateFireworksButton = new(0, 0);
        PlayerListScrollUp = new(0, Keys.Up);
        PlayerListScrollDown = new(0, Keys.Down);
        EmoteWheelSendEmote = new(Buttons.RightStick, 0);
    }

    public void ResetEmotes() => EmoteEntries = CreateDefaultEmotes();

    private static List<EmoteSettings> CreateDefaultEmotes()
    {
        string[] defaults = [
            "i:collectables/heartgem/0/spin",
            "i:collectables/strawberry",
            "Hi!",
            "Too slow!",
            "p:madeline/normal04",
            "p:ghost/scoff03",
            "p:theo/yolo0 3 2 1 2 !",
            "p:granny/laugh"
        ];
        return defaults.Select((content, i) => new EmoteSettings { Content = content, Key = Keys.D1 + i }).ToList();
    }

    public IEnumerable<ButtonBinding> GetButtonBindings()
    {
        return [
            ChatButton, ChatCommandButton, ChatTabFocusButton, PlayerListButton,
            .. EmoteEntries.Select(e => e.Button),
            CreateFireworksButton,
            PlayerListScrollUp, PlayerListScrollDown,
            EmoteWheelSendEmote
        ];
    }

    private static float GetScaleValue(int scale) => scale switch
    {
        1 => 4f,
        2 => 6f,
        3 => 8f,
        4 => 10f,
        5 => 12f,
        6 => 20f,
    } / 24f;

    private static float GetPowSmoothScaleValue(int scale)
    {
        const int range = 20;
        const float minScale = 0.25f;
        const float maxScale = 0.8f;
        float t = Math.Clamp(
            (scale - 1) / (float)(range - 1),
            0f,
            1f
        );

        return minScale * (float)Math.Pow(maxScale / minScale, t);
    }


    private void NotifySettingsChanged(SettingsCategory category)
        => SettingsChanged?.Invoke(this, category);
}
