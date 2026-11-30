using Bulwark.Core.Compliance.Facts;

namespace Bulwark.Platform.Windows.Compliance;

/// <summary>八组事实的采集类；测试中可以替换其中任意一个。</summary>
internal sealed record ComplianceFactCollectors(
    IFactCollector<OsFacts> Os,
    IFactCollector<DefenderFacts> Defender,
    IFactCollector<FirewallFacts> Firewall,
    IFactCollector<EncryptionFacts> Encryption,
    IFactCollector<UpdateFacts> Updates,
    IFactCollector<AccountFacts> Accounts,
    IFactCollector<SecureBootFacts> SecureBoot,
    IFactCollector<HardeningFacts> Hardening)
{
    public static ComplianceFactCollectors CreateDefault() => new(
        new OsFactCollector(),
        new DefenderFactCollector(),
        new FirewallFactCollector(),
        new EncryptionFactCollector(),
        new UpdateFactCollector(),
        new AccountFactCollector(),
        new SecureBootFactCollector(),
        new HardeningFactCollector());
}
