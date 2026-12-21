namespace MiaoNet.Shared;

public readonly struct Audience
{
    public const int MaxTargets = 128;
    private readonly int[]? targets;

    public AudienceScope Scope { get; }
    internal IReadOnlyList<int> Targets => targets ?? [];

    private Audience(AudienceScope scope, int[]? targets = null)
    {
        Scope = scope;
        this.targets = targets;
    }

    public static Audience Map => default;
    public static Audience Channel => new(AudienceScope.Channel);
    public static Audience Global => new(AudienceScope.Global);

    public static Audience Player(int playerID)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(playerID);
        return new(AudienceScope.Player, [playerID]);
    }

    public static Audience Players(ReadOnlySpan<int> playerIDs)
    {
        if (playerIDs.Length is 0 or > MaxTargets || playerIDs.ContainsAnyInRange(int.MinValue, 0))
            throw new ArgumentOutOfRangeException(nameof(playerIDs));
        return new(AudienceScope.Players, playerIDs.ToArray());
    }

    internal void Serialize(ref RefBinaryWriter writer)
    {
        writer.Write((byte)Scope);
        if (Scope == AudienceScope.Players)
            writer.Write((byte)Targets.Count);
        if (targets is not null)
            foreach (int id in targets)
                writer.Write7BitEncodedInt(id);
    }

    internal static Audience Deserialize(ref RefBinaryReader reader)
    {
        AudienceScope scope = (AudienceScope)reader.ReadByte();
        if (scope is AudienceScope.Map or AudienceScope.Channel or AudienceScope.Global)
            return new(scope);
        int count = scope switch
        {
            AudienceScope.Player => 1,
            AudienceScope.Players => reader.ReadByte(),
            _ => throw new InvalidDataException(SR.InvalidModAudience)
        };
        if (count is 0 or > MaxTargets)
            throw new InvalidDataException(SR.InvalidModAudience);
        int[] ids = new int[count];
        for (int i = 0; i < count; i++)
        {
            ids[i] = reader.Read7BitEncodedInt();
            if (ids[i] <= 0)
                throw new InvalidDataException(SR.InvalidModAudience);
        }
        return new(scope, ids);
    }
}
