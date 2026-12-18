namespace Celeste.Mod.MiaoNet;

internal class SR
{
    public const string SegmentsEmptyButCapture = "Segments must not be empty if capturing rest segment is set to true.";
    public const string PlayerNotFound = "Player with id {0} is not found.";
    public const string AtlasCategoryNotFound = "Atlas of category not found.";
    public const string FrameNotFound = "Could not find frame {0}.";
    public const string AvatarManagerUsedBeforeEverestInitialization
        = "AvatarManager was used before Everest finished initializing.";
    public const string CouldNotConnectToAllowedPublicAvatarHost
        = "Could not connect to an allowed public avatar host.";
    public const string EverestEmojiCacheClearMethodNotFound = "Could not find Everest method {0} on type {1}.";
    public const string EverestEmojiPrivateFieldNotFound = "Could not find Everest private field {0} on type {1}.";
    public const string EverestEmojiPrivateFieldIsNull = "Everest private field {0} on type {1} is null.";
}
