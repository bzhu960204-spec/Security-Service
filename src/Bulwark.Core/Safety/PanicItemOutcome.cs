namespace Bulwark.Core.Safety;

public sealed record PanicItemOutcome(string Description, bool Succeeded, string? Error);
