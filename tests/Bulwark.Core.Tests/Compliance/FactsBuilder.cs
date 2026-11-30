using Bulwark.Core.Compliance.Facts;

namespace Bulwark.Core.Tests.Compliance;

/// <summary>默认构造一个“全部达标”的专业版快照；With... 方法修改单组事实。</summary>
internal sealed class FactsBuilder
{
    public static readonly DateTimeOffset DefaultCollectedAt = new(2026, 6, 15, 12, 0, 0, TimeSpan.Zero);

    private DateTimeOffset _collectedAt = DefaultCollectedAt;

    private Fact<OsFacts> _os = Fact<OsFacts>.Of(new OsFacts
    {
        EditionId = "Professional",
        BuildNumber = 26100,
        DisplayVersion = "24H2",
    });

    private Fact<DefenderFacts> _defender = Fact<DefenderFacts>.Of(new DefenderFacts
    {
        AmRunningMode = "Normal",
        AntivirusEnabled = true,
        RealTimeProtectionEnabled = true,
        BehaviorMonitorEnabled = true,
        IoavProtectionEnabled = true,
        OnAccessProtectionEnabled = true,
        IsTamperProtected = true,
        SignatureLastUpdated = DefaultCollectedAt - TimeSpan.FromHours(5),
        QuickScanEndTime = DefaultCollectedAt - TimeSpan.FromDays(1),
        PuaProtection = 1,
        MapsReporting = 2,
    });

    private Fact<FirewallFacts> _firewall = Fact<FirewallFacts>.Of(new FirewallFacts
    {
        Profiles =
        [
            new FirewallProfileFact("Domain", true, "Block"),
            new FirewallProfileFact("Private", true, "Block"),
            new FirewallProfileFact("Public", true, "Block"),
        ],
    });

    private Fact<EncryptionFacts> _encryption = Fact<EncryptionFacts>.Of(new EncryptionFacts
    {
        SystemDriveProtection = EncryptionProtection.On,
    });

    private Fact<UpdateFacts> _updates = Fact<UpdateFacts>.Of(new UpdateFacts
    {
        LastHotfixInstalledOn = DefaultCollectedAt - TimeSpan.FromDays(10),
        UpdateServiceStartType = "Manual",
    });

    private Fact<AccountFacts> _accounts = Fact<AccountFacts>.Of(new AccountFacts
    {
        ConsoleUserName = @"PC\user",
        ConsoleUserIsAdministrator = false,
        AdministratorMemberCount = 2,
        BuiltinAdministratorEnabled = false,
        GuestEnabled = false,
    });

    private Fact<SecureBootFacts> _secureBoot = Fact<SecureBootFacts>.Of(new SecureBootFacts
    {
        UefiSecureBootEnabled = true,
    });

    private Fact<HardeningFacts> _hardening = Fact<HardeningFacts>.Of(new HardeningFacts
    {
        UacEnabled = true,
        ConsentPromptBehaviorAdmin = 5,
        PromptOnSecureDesktop = true,
        SmartScreenEnabled = true,
        AutoRunDisabledForAllDrives = true,
        Smb1ServerEnabled = false,
        RemoteDesktopEnabled = false,
    });

    public FactsBuilder WithCollectedAt(DateTimeOffset collectedAt)
    {
        _collectedAt = collectedAt;
        return this;
    }

    public FactsBuilder WithOs(Fact<OsFacts> fact) => Set(ref _os, fact);

    public FactsBuilder WithOs(Func<OsFacts, OsFacts> change) => Change(ref _os, change);

    public FactsBuilder WithDefender(Fact<DefenderFacts> fact) => Set(ref _defender, fact);

    public FactsBuilder WithDefender(Func<DefenderFacts, DefenderFacts> change) => Change(ref _defender, change);

    public FactsBuilder WithFirewall(Fact<FirewallFacts> fact) => Set(ref _firewall, fact);

    public FactsBuilder WithFirewall(Func<FirewallFacts, FirewallFacts> change) => Change(ref _firewall, change);

    public FactsBuilder WithEncryption(Fact<EncryptionFacts> fact) => Set(ref _encryption, fact);

    public FactsBuilder WithEncryption(Func<EncryptionFacts, EncryptionFacts> change) => Change(ref _encryption, change);

    public FactsBuilder WithUpdates(Fact<UpdateFacts> fact) => Set(ref _updates, fact);

    public FactsBuilder WithUpdates(Func<UpdateFacts, UpdateFacts> change) => Change(ref _updates, change);

    public FactsBuilder WithAccounts(Fact<AccountFacts> fact) => Set(ref _accounts, fact);

    public FactsBuilder WithAccounts(Func<AccountFacts, AccountFacts> change) => Change(ref _accounts, change);

    public FactsBuilder WithSecureBoot(Fact<SecureBootFacts> fact) => Set(ref _secureBoot, fact);

    public FactsBuilder WithSecureBoot(Func<SecureBootFacts, SecureBootFacts> change) => Change(ref _secureBoot, change);

    public FactsBuilder WithHardening(Fact<HardeningFacts> fact) => Set(ref _hardening, fact);

    public FactsBuilder WithHardening(Func<HardeningFacts, HardeningFacts> change) => Change(ref _hardening, change);

    /// <summary>把除 <paramref name="keep"/> 以外的事实组都设为不可用。</summary>
    public FactsBuilder WithOnlyAvailable(params FactGroup[] keep)
    {
        const string reason = "测试：该组不可用";
        if (!keep.Contains(FactGroup.Os))
        {
            _os = Fact<OsFacts>.Unavailable(reason);
        }

        if (!keep.Contains(FactGroup.Defender))
        {
            _defender = Fact<DefenderFacts>.Unavailable(reason);
        }

        if (!keep.Contains(FactGroup.Firewall))
        {
            _firewall = Fact<FirewallFacts>.Unavailable(reason);
        }

        if (!keep.Contains(FactGroup.Encryption))
        {
            _encryption = Fact<EncryptionFacts>.Unavailable(reason);
        }

        if (!keep.Contains(FactGroup.Updates))
        {
            _updates = Fact<UpdateFacts>.Unavailable(reason);
        }

        if (!keep.Contains(FactGroup.Accounts))
        {
            _accounts = Fact<AccountFacts>.Unavailable(reason);
        }

        if (!keep.Contains(FactGroup.SecureBoot))
        {
            _secureBoot = Fact<SecureBootFacts>.Unavailable(reason);
        }

        if (!keep.Contains(FactGroup.Hardening))
        {
            _hardening = Fact<HardeningFacts>.Unavailable(reason);
        }

        return this;
    }

    public ComplianceFacts Build() => new()
    {
        CollectedAt = _collectedAt,
        Os = _os,
        Defender = _defender,
        Firewall = _firewall,
        Encryption = _encryption,
        Updates = _updates,
        Accounts = _accounts,
        SecureBoot = _secureBoot,
        Hardening = _hardening,
    };

    private FactsBuilder Set<T>(ref Fact<T> field, Fact<T> fact)
        where T : class
    {
        field = fact;
        return this;
    }

    private FactsBuilder Change<T>(ref Fact<T> field, Func<T, T> change)
        where T : class
    {
        var current = field.Value ?? throw new InvalidOperationException("Cannot change an unavailable fact group.");
        field = Fact<T>.Of(change(current));
        return this;
    }
}
