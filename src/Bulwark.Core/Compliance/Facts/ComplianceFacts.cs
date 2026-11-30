namespace Bulwark.Core.Compliance.Facts;

/// <summary>一次采集得到的不可变事实快照。每组事实独立，可以单独不可用（ADR-0010 §2）。</summary>
public sealed record ComplianceFacts
{
    public required DateTimeOffset CollectedAt { get; init; }

    public required Fact<OsFacts> Os { get; init; }

    public required Fact<DefenderFacts> Defender { get; init; }

    public required Fact<FirewallFacts> Firewall { get; init; }

    public required Fact<EncryptionFacts> Encryption { get; init; }

    public required Fact<UpdateFacts> Updates { get; init; }

    public required Fact<AccountFacts> Accounts { get; init; }

    public required Fact<SecureBootFacts> SecureBoot { get; init; }

    public required Fact<HardeningFacts> Hardening { get; init; }
}
