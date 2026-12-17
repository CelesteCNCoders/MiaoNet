using MiaoNet.Shared;

namespace MiaoNet.Server;

public sealed class KickReasonStrings
{
    public string TooManyFollowers { get; set; } = string.Empty;

    public string TooManyFireworks { get; set; } = string.Empty;

    public string ChatTooLong { get; set; } = string.Empty;
}

public sealed class KickReasonOptions
{
    public required KickReasonStrings SChinese { get; set; }

    public required KickReasonStrings English { get; set; }

    public static bool IsConfigured(KickReasonOptions options)
        => options.SChinese is not null && options.English is not null;

    public KickReasonStrings Get(LanguageCode languageCode) => languageCode switch
    {
        LanguageCode.SChinese => SChinese,
        LanguageCode.English => English,
        _ => English
    };
}
