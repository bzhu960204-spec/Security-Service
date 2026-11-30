namespace Bulwark.Core.Safety;

/// <param name="Trigger">"auto" / "user" / "panic"。</param>
public sealed record MutationContext(string? CorrelationId, string? ActorSid, string Trigger);
