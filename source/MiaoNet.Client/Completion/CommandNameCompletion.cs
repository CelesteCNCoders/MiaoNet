using Celeste.Mod.ChatInputBox;

namespace Celeste.Mod.MiaoNet;

internal static class CommandNameCompletion
{
    public static IReadOnlyList<Completion> Complete(
        IReadOnlyCollection<MiaoNetCommand> commands, string fragment
    )
    {
        List<(Completion Completion, CommandNameMatch Match)> matches = [];
        foreach (MiaoNetCommand command in commands)
        {
            if (TryMatch(command, fragment, out CommandNameMatch match))
                matches.Add((Build(command, match, fragment), match));
        }

        return matches
            .OrderBy(m => m.Match.Key)
            .Select(m => m.Completion)
            .ToList();
    }

    private static bool TryMatch(MiaoNetCommand command, string fragment, out CommandNameMatch best)
    {
        best = default;
        bool found = false;
        List<string> matchedAliases = [];

        if (TryMatchTarget(command.Name, fragment, out bool nameIsPrefix))
        {
            best = new CommandNameMatch(command.Name, nameIsPrefix, IsAlias: false, []);
            found = true;
        }

        if (command.Aliases is not null)
        {
            foreach (string alias in command.Aliases)
            {
                if (!TryMatchTarget(alias, fragment, out bool aliasIsPrefix))
                    continue;
                if (fragment.Length > 0)
                    matchedAliases.Add(alias);
                if (!found || (!aliasIsPrefix, true).CompareTo(best.Key) < 0)
                {
                    best = new CommandNameMatch(alias, aliasIsPrefix, IsAlias: true, []);
                    found = true;
                }
            }
        }

        if (found)
            best = best with { MatchedAliases = matchedAliases };
        return found;
    }

    private static bool TryMatchTarget(string target, string fragment, out bool isPrefix)
    {
        int index = target.IndexOf(fragment, StringComparison.OrdinalIgnoreCase);
        isPrefix = index == 0;
        return index >= 0;
    }

    private static Completion Build(
        MiaoNetCommand command, CommandNameMatch match, string fragment)
        => new(
            match.Spelling,
            Display(command.Name, match.MatchedAliases),
            fragment.Length
        );

    private static string Display(string name, IReadOnlyList<string> matchedAliases)
        => matchedAliases.Count == 0
            ? name
            : $"{name} ({string.Join(", ", matchedAliases)})";

    private readonly record struct CommandNameMatch(
        string Spelling, bool IsPrefix, bool IsAlias, IReadOnlyList<string> MatchedAliases)
    {
        /// <summary>Sort key: prefix before infix, then name before alias.</summary>
        public (bool IsInfix, bool IsAlias) Key => (!IsPrefix, IsAlias);
    }
}
