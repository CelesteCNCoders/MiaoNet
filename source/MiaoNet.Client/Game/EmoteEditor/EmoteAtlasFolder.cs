using System.Globalization;

namespace Celeste.Mod.MiaoNet;

internal sealed class EmoteAtlasFolder
{
    public List<string> Folders { get; }
    public List<string> Entries { get; }
    public Dictionary<string, List<string>> Groups { get; } = new(StringComparer.OrdinalIgnoreCase);

    public EmoteAtlasFolder(IEnumerable<string> keys, string path)
    {
        var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string key in keys)
        {
            if (!key.StartsWith(path, StringComparison.OrdinalIgnoreCase))
                continue;
            int slash = key.IndexOf('/', path.Length);
            if (slash >= 0)
                folders.Add(key[..(slash + 1)]);
            else
                files.Add(key);
        }

        var entries = new HashSet<string>(files, StringComparer.OrdinalIgnoreCase);
        foreach (string file in files)
        {
            int end = file.Length;
            while (end > path.Length && char.IsAsciiDigit(file[end - 1]))
                end--;
            if (end == file.Length || end == path.Length)
                continue;
            string stem = file[..end];
            if (file[^1] != '1' || file.AsSpan(end, file.Length - end - 1).ContainsAnyExcept('0') || Groups.ContainsKey(stem))
                continue;

            var frames = ResolveFrames(stem, files.Contains);
            if (frames.Count < 2)
                continue;
            Groups.Add(stem, frames);
            entries.ExceptWith(frames);
            entries.Add(stem);
        }

        // A remaining numbered texture can itself start a sequence, e.g. o1, o11, o12.
        foreach (string key in entries)
        {
            if (key.Length == path.Length || !char.IsAsciiDigit(key[^1]))
                continue;
            var frames = ResolveFrames(key, files.Contains);
            if (frames.Count > 1)
                Groups.Add(key, frames);
        }

        Folders = folders.Order(StringComparer.OrdinalIgnoreCase).ToList();
        Entries = entries.Order(StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static List<string> ResolveFrames(string stem, Func<string, bool> has)
    {
        List<string> frames = [];
        if (has(stem))
            frames.Add(stem);
        // Atlas resolves the exact key first, then tries up to five leading zeroes.
        for (int i = frames.Count; ; i++)
        {
            string suffix = i.ToString(CultureInfo.InvariantCulture);
            for (int padding = 0; padding <= 5; padding++)
            {
                string key = stem + suffix;
                if (has(key))
                {
                    frames.Add(key);
                    break;
                }
                suffix = "0" + suffix;
            }
            if (frames.Count == i)
                return frames;
        }
    }
}
