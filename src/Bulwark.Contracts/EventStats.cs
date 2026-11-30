namespace Bulwark.Contracts;

public sealed record EventStats
{
    public required long Total { get; init; }

    public required IReadOnlyDictionary<string, long> ByCategory { get; init; }

    public required long Info { get; init; }

    public required long Warning { get; init; }

    public required long Critical { get; init; }
}
