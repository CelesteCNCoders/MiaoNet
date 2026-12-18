using System.Globalization;
using System.Text;

namespace Celeste.Mod.MiaoNet;

internal static class MiaoNetEmojiRegistry
{
    private const string AvatarEmojiPrefix = "\0mn_avt_";
    private const string UnloadedEmojiName = "\0mn_avt_unloaded";
    private static readonly Dictionary<string, VirtualTexture> avatarTextures = [];

    public static string GetAvatarEmojiId(int playerID)
        => $"{AvatarEmojiPrefix}{playerID}";

    public static IReadOnlyList<string> GetStatusLines()
    {
        Dictionary<string, int> ids = EverestEmojiRegistryAccess.GetIds();
        List<string> registered = EverestEmojiRegistryAccess.GetRegistered();
        List<PixelFontCharacter> characters = EverestEmojiRegistryAccess.GetCharacters();
        PixelFont[] fonts = EverestEmojiRegistryAccess.GetLoadedFonts().Values
            .Append(MiaoNetFont.ENZhsFont)
            .Distinct()
            .ToArray();
        Dictionary<int, int> characterCounts = characters
            .GroupBy(character => character.Character - Emoji.Start)
            .ToDictionary(group => group.Key, group => group.Count());
        List<string> lines = [];

        lock (ids)
        {
            lines.Add($"Emoji registry: {registered.Count} slots, {ids.Count} name mappings, {characters.Count} character records, {fonts.Length} fonts, {avatarTextures.Count} owned avatar textures.");

            for (int index = 0; index < registered.Count; index++)
            {
                string name = registered[index];
                char character = (char)(Emoji.Start + index);
                bool hasIdMapping = ids.TryGetValue(name, out int mappedId);
                int characterCount = characterCounts.GetValueOrDefault(index);
                string mappedFonts = string.Join(",", fonts
                    .Where(font => font.Sizes.Any(size => size.Characters.ContainsKey(character)))
                    .Select(font => font.Face));

                lines.Add(
                    $"Emoji[{index}] {FormatName(name)}: code={((int)character):X4}, id={(hasIdMapping ? mappedId.ToString(CultureInfo.InvariantCulture) : "missing")}, "
                    + $"characters={characterCount}, monochrome={Emoji.IsMonochrome(character)}, fonts=[{mappedFonts}]"
                );
            }
        }

        return lines;

        static string FormatName(string name)
        {
            StringBuilder builder = new();
            foreach (char character in name)
            {
                if (char.IsControl(character))
                    builder.Append("\\u").Append(((int)character).ToString("X4", CultureInfo.InvariantCulture));
                else
                    builder.Append(character);
            }
            return builder.ToString();
        }
    }

    public static void RegisterAvatar(string id, MTexture texture, VirtualTexture? ownedTexture = null)
    {
        Emoji.Register(id, texture, 64, 64);
        Emoji.Fill(MiaoNetFont.ENZhsFont);
        if (avatarTextures.Remove(id, out VirtualTexture? previousTexture))
        {
            Logger.Debug(LT.MiaoNetAvatar, $"Replacing avatar emoji {FormatEmojiId(id)} and disposing its previous texture.");
            previousTexture.Dispose();
        }
        if (ownedTexture is not null)
        {
            avatarTextures.Add(id, ownedTexture);
            Logger.Debug(LT.MiaoNetAvatar, $"Registered avatar emoji {FormatEmojiId(id)} with an owned texture.");
        }
        else
        {
            Logger.Debug(LT.MiaoNetAvatar, $"Registered avatar emoji {FormatEmojiId(id)} with a shared texture.");
        }
    }

    public static void UnregisterAvatars()
    {
        Dictionary<string, int> ids = EverestEmojiRegistryAccess.GetIds();
        List<string> registered = EverestEmojiRegistryAccess.GetRegistered();
        List<PixelFontCharacter> characters = EverestEmojiRegistryAccess.GetCharacters();
        int unregisteredCount = 0;

        lock (ids)
        {
            HashSet<int> removedIds = [];
            for (int i = 0; i < registered.Count; i++)
            {
                string name = registered[i];
                if (name.StartsWith(AvatarEmojiPrefix, StringComparison.Ordinal) && ids.Remove(name, out int id))
                {
                    removedIds.Add(id);
                    registered[i] = UnloadedEmojiName;
                    unregisteredCount++;
                }
            }

            for (int i = characters.Count - 1; i >= 0; i--)
            {
                if (removedIds.Contains(characters[i].Character - Emoji.Start))
                    characters.RemoveAt(i);
            }

            foreach (PixelFont font in EverestEmojiRegistryAccess.GetLoadedFonts().Values.Append(MiaoNetFont.ENZhsFont).Distinct())
            {
                foreach (PixelFontSize size in font.Sizes)
                {
                    foreach (int id in removedIds)
                        size.Characters.Remove(Emoji.Start + id);
                }
            }
        }

        EverestEmojiRegistryAccess.ClearApplyCache();

        int disposedTextureCount = avatarTextures.Count;
        foreach (VirtualTexture texture in avatarTextures.Values)
            texture.Dispose();
        avatarTextures.Clear();
        Logger.Debug(
            LT.MiaoNetAvatar,
            $"Unregistered {unregisteredCount} avatar emojis and disposed {disposedTextureCount} avatar textures."
        );
    }

    private static string FormatEmojiId(string id)
        => id.Replace("\0", "\\0", StringComparison.Ordinal);
}
