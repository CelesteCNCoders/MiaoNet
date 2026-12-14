namespace Celeste.Mod.MiaoNet;

internal static class HereCommandScope
{
    internal static IReadOnlyList<string> Values { get; } = ["view", "room", "map"];

    internal enum Type
    {
        View,
        Room,
        Map
    }

    internal static bool TryParse(string token, out Type scope)
    {
        for (int i = 0; i < Values.Count; i++)
        {
            if (string.Equals(token, Values[i], StringComparison.OrdinalIgnoreCase))
            {
                scope = (Type)i;
                return true;
            }
        }

        scope = default;
        return false;
    }
}
