using System.Globalization;
using System.Reflection;
using Celeste.Mod.Helpers;

namespace Celeste.Mod.MiaoNet;

// Emoji unregistration relies on Everest private APIs and may break when its implementation changes.
internal static class EverestEmojiRegistryAccess
{
    private const BindingFlags PrivateMembers = BindingFlags.Static | BindingFlags.NonPublic;

    private static readonly FieldInfo EmojiIdsField = GetField(typeof(Emoji), "_IDs");
    private static readonly FieldInfo EmojiRegisteredField = GetField(typeof(Emoji), "_Registered");
    private static readonly FieldInfo EmojiCharactersField = GetField(typeof(Emoji), "_Chars");
    private static readonly FieldInfo EmojiApplyCacheField = GetField(typeof(Emoji), "cachedApplies");
    private static readonly FieldInfo LoadedFontsField = GetField(typeof(Fonts), "loadedFonts");
    private static readonly MethodInfo CacheClearMethod = typeof(CacheHelper<string, string>).GetMethod(
        "Clear",
        BindingFlags.Instance | BindingFlags.Public
    ) ?? throw new MissingMethodException(string.Format(
        CultureInfo.InvariantCulture,
        SR.EverestEmojiCacheClearMethodNotFound,
        "Clear",
        typeof(CacheHelper<string, string>).FullName
    ));

    public static Dictionary<string, int> GetIds()
        => GetValue<Dictionary<string, int>>(EmojiIdsField);

    public static List<string> GetRegistered()
        => GetValue<List<string>>(EmojiRegisteredField);

    public static List<PixelFontCharacter> GetCharacters()
        => GetValue<List<PixelFontCharacter>>(EmojiCharactersField);

    public static Dictionary<string, PixelFont> GetLoadedFonts()
        => GetValue<Dictionary<string, PixelFont>>(LoadedFontsField);

    public static void ClearApplyCache()
        => CacheClearMethod.Invoke(GetValue<CacheHelper<string, string>>(EmojiApplyCacheField), null);

    private static FieldInfo GetField(Type type, string name)
        => type.GetField(name, PrivateMembers)
            ?? throw new MissingFieldException(string.Format(
                CultureInfo.InvariantCulture,
                SR.EverestEmojiPrivateFieldNotFound,
                name,
                type.FullName
            ));

    private static T GetValue<T>(FieldInfo field)
        => (T)(field.GetValue(null)
            ?? throw new InvalidOperationException(string.Format(
                CultureInfo.InvariantCulture,
                SR.EverestEmojiPrivateFieldIsNull,
                field.Name,
                field.DeclaringType?.FullName
            )));
}
