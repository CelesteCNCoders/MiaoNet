using Celeste.Mod.ChatInputBox;

namespace Celeste.Mod.MiaoNet;

public sealed class ChatCompletionProvider : ICompletionProvider
{
    private readonly MiaoNetContext context;
    private readonly CommandCompletionSource commands;
    private readonly MentionCompletionSource mentions;

    public ChatCompletionProvider(MiaoNetContext context, CommandParser parser)
    {
        this.context = context;
        commands = new(context, parser);
        mentions = new(context);
    }

    public IEnumerable<Completion>? GetCompletions(string input)
    {
        if (context.ClientState is null)
            return null;

        IEnumerable<Completion>? completions = commands.GetCompletions(input);
        if (completions is not null)
            return completions;

        IEnumerable<Completion>? mentionCompletions = mentions.GetCompletions(input);
        IEnumerable<Completion>? emojiCompletions = EmojiCompletionSource.GetCompletions(Emoji.Apply(input));
        if (mentionCompletions is not null && emojiCompletions is not null)
            return mentionCompletions.Concat(emojiCompletions);
        return mentionCompletions ?? emojiCompletions;
    }
}
