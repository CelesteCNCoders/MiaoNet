using Celeste.Mod.ChatInputBox;
using MiaoNet.Shared;

namespace Celeste.Mod.MiaoNet;

internal sealed class MentionCompletionSource
{
    private const StringComparison sc = StringComparison.OrdinalIgnoreCase;

    private readonly MiaoNetContext context;

    public MentionCompletionSource(MiaoNetContext context)
    {
        this.context = context;
    }

    public IEnumerable<Completion>? GetCompletions(string input)
    {
        if (context.ClientState is not { } state)
            return null;

        int atIndex = ChatFreeTextScanner.FindTrailingMentionStart(input);
        if (atIndex == -1)
            return null;

        string partial = input[(atIndex + 1)..];
        int remove = partial.Length;
        return from p in state.AllPlayers
               let name = p.Info.Name
               where name.Contains(partial, sc)
               select new Completion(name, name, remove);
    }
}
