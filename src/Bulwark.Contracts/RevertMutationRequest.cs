namespace Bulwark.Contracts;

public sealed record RevertMutationRequest
{
    public required long MutationId { get; init; }
}
