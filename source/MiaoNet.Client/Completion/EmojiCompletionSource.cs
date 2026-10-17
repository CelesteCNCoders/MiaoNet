using Celeste.Mod.ChatInputBox;

namespace Celeste.Mod.MiaoNet;

internal static class EmojiCompletionSource
{
    public static IEnumerable<Completion>? GetCompletions(string input)
    {
        int lastColonIndex = input.LastIndexOf(':');
        if (lastColonIndex == -1)
            return null;

        string afterColon = input[(lastColonIndex + 1)..];
        if (!afterColon.All(c => char.IsAsciiLetterOrDigit(c) || c == '_'))
            return null;

        int remove = input.Length - lastColonIndex - 1;
        return from e in Emoji.Registered
               where !e.StartsWith('\0')
               where e.Contains(afterColon, StringComparison.OrdinalIgnoreCase)
               select new Completion(e, $"{(char)(Emoji.Get(e) + Emoji.Start)} {e}", remove, ':', shouldCloseMenu: true);
    }
}
