namespace Bulwark.Contracts;

public sealed record PanicItemResult
{
    public required string Description { get; init; }

    public required bool Succeeded { get; init; }

    public string? Error { get; init; }
}
