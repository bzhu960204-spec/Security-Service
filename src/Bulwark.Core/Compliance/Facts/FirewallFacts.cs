namespace Bulwark.Core.Compliance.Facts;

public sealed record FirewallFacts
{
    public required IReadOnlyList<FirewallProfileFact> Profiles { get; init; }
}
