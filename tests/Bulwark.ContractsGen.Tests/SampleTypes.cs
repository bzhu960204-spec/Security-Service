namespace Bulwark.ContractsGen.Tests;

public enum SampleKind
{
    First,
    Second,
}

public sealed record SampleChild
{
    public required string Name { get; init; }
}

public sealed record SampleMapping
{
    public required string Text { get; init; }

    public required DateTimeOffset When { get; init; }

    public required Guid Identifier { get; init; }

    public required int Count { get; init; }

    public required long Big { get; init; }

    public required double Ratio { get; init; }

    public required bool Flag { get; init; }

    public string? OptionalText { get; init; }

    public int? OptionalNumber { get; init; }

    public required SampleKind Kind { get; init; }

    public required IReadOnlyList<string> Names { get; init; }

    public required IReadOnlyList<SampleKind> Kinds { get; init; }

    public required IReadOnlyList<SampleChild> Children { get; init; }

    public required IReadOnlyList<string?> NullableNames { get; init; }

    public required IReadOnlyDictionary<string, int> Counts { get; init; }

    public required SampleChild Child { get; init; }

    public SampleChild? OptionalChild { get; init; }
}

public static class SampleCodes
{
    public const int Positive = 1;

    public const int Negative = -32001;
}

public sealed record UnsupportedDateTime
{
    public required DateTime Value { get; init; }
}

public sealed record UnsupportedObject
{
    public required object Value { get; init; }
}

public sealed record UnsupportedDecimal
{
    public required decimal Value { get; init; }
}

public sealed record UnsupportedDictionaryKey
{
    public required IReadOnlyDictionary<int, string> Value { get; init; }
}

public sealed record UnsupportedUnlistedReference
{
    public required SampleChild Value { get; init; }
}
