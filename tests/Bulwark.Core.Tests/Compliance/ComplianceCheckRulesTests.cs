using Bulwark.Core.Compliance;
using Bulwark.Core.Compliance.Checks;
using Bulwark.Core.Compliance.Facts;

namespace Bulwark.Core.Tests.Compliance;

/// <summary>每条规则的表驱动测试：Pass / Warning / Fail / Unknown（事实不可用）/ NotApplicable 与阈值边界。</summary>
public sealed class ComplianceCheckRulesTests
{
    private const string UnavailableReason = "测试：无法读取";
    private const string NotPrimaryDetail = "Defender 不是当前的主防护";

    private static readonly DateTimeOffset T = FactsBuilder.DefaultCollectedAt;
    private static readonly TimeSpan OneSecond = TimeSpan.FromSeconds(1);

    private static readonly IReadOnlyDictionary<string, RuleCase> Cases = BuildCases().ToDictionary(c => c.Name, StringComparer.Ordinal);

    public static TheoryData<string> CaseNames => new(Cases.Keys.Order(StringComparer.Ordinal));

    public static TheoryData<string> CheckIds => new(ExpectedChecks.All.Select(e => e.Id));

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void Evaluate_Case_ReturnsExpectedResult(string name)
    {
        var testCase = Cases[name];
        var facts = testCase.Arrange(new FactsBuilder()).Build();

        var result = testCase.Check.Evaluate(facts);

        Assert.Equal(testCase.Check.Id, result.CheckId);
        Assert.Equal(testCase.Expected, result.Status);
        Assert.False(string.IsNullOrWhiteSpace(result.Detail));
        if (testCase.ExpectedDetail is not null)
        {
            Assert.Equal(testCase.ExpectedDetail, result.Detail);
        }

        if (result.Status is ComplianceStatus.Fail or ComplianceStatus.Warning)
        {
            Assert.False(string.IsNullOrWhiteSpace(result.Recommendation));
        }
        else
        {
            Assert.Null(result.Recommendation);
        }
    }

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void Evaluate_Case_SetsRemediationIdOnlyWhenFailingAndRemediable(string name)
    {
        var testCase = Cases[name];
        var expectedRemediation = ExpectedChecks.For(testCase.Check.Id).RemediationId;

        var result = testCase.Check.Evaluate(testCase.Arrange(new FactsBuilder()).Build());

        if (result.Status is ComplianceStatus.Fail or ComplianceStatus.Warning)
        {
            Assert.Equal(expectedRemediation, result.RemediationId);
        }
        else
        {
            Assert.Null(result.RemediationId);
        }
    }

    [Fact]
    public void Cases_EveryCheck_HasPassFailOrWarningAndUnknownCase()
    {
        foreach (var expectation in ExpectedChecks.All)
        {
            var statuses = Cases.Values.Where(c => c.Check.Id == expectation.Id).Select(c => c.Expected).ToHashSet();

            Assert.Contains(ComplianceStatus.Pass, statuses);
            Assert.True(
                statuses.Contains(ComplianceStatus.Fail) || statuses.Contains(ComplianceStatus.Warning),
                $"{expectation.Id} has no failing case.");
            Assert.Contains(ComplianceStatus.Unknown, statuses);
        }
    }

    [Theory]
    [MemberData(nameof(CheckIds))]
    public void Evaluate_OnlyRequiredGroupsAvailable_StillPasses(string checkId)
    {
        var expectation = ExpectedChecks.For(checkId);
        var check = ComplianceChecks.All.Single(c => c.Id == checkId);
        var facts = new FactsBuilder().WithOnlyAvailable(expectation.RequiredGroups).Build();

        var result = check.Evaluate(facts);

        Assert.Equal(ComplianceStatus.Pass, result.Status);
    }

    [Fact]
    public void EncryptionSystemDrive_OffOnHomeVersusProfessional_WarnsOrFails()
    {
        var check = new EncryptionSystemDriveCheck();
        FactsBuilder Off(string edition) => new FactsBuilder()
            .WithOs(o => o with { EditionId = edition })
            .WithEncryption(e => e with { SystemDriveProtection = EncryptionProtection.Off });

        var home = check.Evaluate(Off("Core").Build());
        var professional = check.Evaluate(Off("Professional").Build());

        Assert.Equal(ComplianceStatus.Warning, home.Status);
        Assert.Contains("家庭版可在设置中开启设备加密，需要硬件支持", home.Detail, StringComparison.Ordinal);
        Assert.Equal(ComplianceStatus.Fail, professional.Status);
        Assert.Contains("BitLocker", professional.Recommendation, StringComparison.Ordinal);
    }

    [Fact]
    public void FirewallProfiles_SomeProfilesOff_DetailListsOnlyClosedProfiles()
    {
        var facts = new FactsBuilder()
            .WithFirewall(f => f with
            {
                Profiles =
                [
                    new FirewallProfileFact("Domain", true, "Block"),
                    new FirewallProfileFact("Private", false, "Block"),
                    new FirewallProfileFact("Public", false, null),
                ],
            })
            .Build();

        var result = new FirewallProfilesCheck().Evaluate(facts);

        Assert.Equal(ComplianceStatus.Fail, result.Status);
        Assert.Contains("专用网络", result.Detail, StringComparison.Ordinal);
        Assert.Contains("公用网络", result.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("域网络", result.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void UpdatesRecent_AnyResult_DetailMentionsDataSourceLag()
    {
        var result = new UpdatesRecentCheck().Evaluate(new FactsBuilder().Build());

        Assert.Contains("依据已安装更新的记录，可能比实际滞后", result.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void DefenderSignatures_CollectedIn2001_UsesSnapshotTimeNotSystemTime()
    {
        var collectedAt = new DateTimeOffset(2001, 6, 1, 8, 0, 0, TimeSpan.Zero);
        var facts = new FactsBuilder()
            .WithCollectedAt(collectedAt)
            .WithDefender(d => d with { SignatureLastUpdated = collectedAt - TimeSpan.FromDays(1) })
            .Build();

        var result = new DefenderSignaturesCheck().Evaluate(facts);

        Assert.Equal(ComplianceStatus.Pass, result.Status);
    }

    private static Func<FactsBuilder, FactsBuilder> Defender(Func<DefenderFacts, DefenderFacts> change) => b => b.WithDefender(change);

    private static Func<FactsBuilder, FactsBuilder> Hardening(Func<HardeningFacts, HardeningFacts> change) => b => b.WithHardening(change);

    private static Func<FactsBuilder, FactsBuilder> Accounts(Func<AccountFacts, AccountFacts> change) => b => b.WithAccounts(change);

    private static Func<FactsBuilder, FactsBuilder> Updates(Func<UpdateFacts, UpdateFacts> change) => b => b.WithUpdates(change);

    private static Func<FactsBuilder, FactsBuilder> DefenderUnavailable() =>
        b => b.WithDefender(Fact<DefenderFacts>.Unavailable(UnavailableReason));

    private static Func<FactsBuilder, FactsBuilder> HardeningUnavailable() =>
        b => b.WithHardening(Fact<HardeningFacts>.Unavailable(UnavailableReason));

    private static Func<FactsBuilder, FactsBuilder> AccountsUnavailable() =>
        b => b.WithAccounts(Fact<AccountFacts>.Unavailable(UnavailableReason));

    private static Func<FactsBuilder, FactsBuilder> UpdatesUnavailable() =>
        b => b.WithUpdates(Fact<UpdateFacts>.Unavailable(UnavailableReason));

    private static Func<FactsBuilder, FactsBuilder> Encryption(EncryptionProtection protection, string edition = "Professional") =>
        b => b.WithOs(o => o with { EditionId = edition })
            .WithEncryption(e => e with { SystemDriveProtection = protection });

    private static Func<FactsBuilder, FactsBuilder> Uac(bool enabled, int consent, bool secureDesktop) =>
        Hardening(h => h with { UacEnabled = enabled, ConsentPromptBehaviorAdmin = consent, PromptOnSecureDesktop = secureDesktop });

    private static IEnumerable<RuleCase> DefenderNotPrimaryCases(IComplianceCheck check)
    {
        yield return new($"{check.Id}: passive mode → NotApplicable", check, Defender(d => d with { AmRunningMode = "Passive Mode" }), ComplianceStatus.NotApplicable, NotPrimaryDetail);
        yield return new($"{check.Id}: EDR block mode → NotApplicable", check, Defender(d => d with { AmRunningMode = "EDR Block Mode" }), ComplianceStatus.NotApplicable, NotPrimaryDetail);
        yield return new($"{check.Id}: running mode null → NotApplicable", check, Defender(d => d with { AmRunningMode = null }), ComplianceStatus.NotApplicable, NotPrimaryDetail);
        yield return new($"{check.Id}: defender unavailable → Unknown", check, DefenderUnavailable(), ComplianceStatus.Unknown, UnavailableReason);
    }

    private static IEnumerable<RuleCase> BuildCases()
    {
        var pass = ComplianceStatus.Pass;
        var warning = ComplianceStatus.Warning;
        var fail = ComplianceStatus.Fail;
        var na = ComplianceStatus.NotApplicable;
        var unknown = ComplianceStatus.Unknown;

        // defender.active
        IComplianceCheck c = new DefenderActiveCheck();
        yield return new("defender.active: normal and enabled → Pass", c, b => b, pass);
        yield return new("defender.active: passive mode → Warning", c, Defender(d => d with { AmRunningMode = "Passive Mode" }), warning, "另一款杀毒软件正在作为主防护运行");
        yield return new("defender.active: SxS passive mode → Warning", c, Defender(d => d with { AmRunningMode = "SxS Passive Mode" }), warning);
        yield return new("defender.active: EDR block mode → Fail", c, Defender(d => d with { AmRunningMode = "EDR Block Mode" }), fail);
        yield return new("defender.active: running mode null → Fail", c, Defender(d => d with { AmRunningMode = null }), fail);
        yield return new("defender.active: normal but antivirus disabled → Fail", c, Defender(d => d with { AntivirusEnabled = false }), fail);
        yield return new("defender.active: defender unavailable → Unknown", c, DefenderUnavailable(), unknown, UnavailableReason);

        // defender.realtime
        c = new DefenderRealtimeCheck();
        yield return new("defender.realtime: on → Pass", c, b => b, pass);
        yield return new("defender.realtime: off → Fail", c, Defender(d => d with { RealTimeProtectionEnabled = false }), fail);
        foreach (var x in DefenderNotPrimaryCases(c))
        {
            yield return x;
        }

        // defender.signatures
        c = new DefenderSignaturesCheck();
        yield return new("defender.signatures: 5 hours → Pass", c, b => b, pass);
        yield return new("defender.signatures: exactly 3 days → Pass", c, Defender(d => d with { SignatureLastUpdated = T - TimeSpan.FromDays(3) }), pass);
        yield return new("defender.signatures: 3 days + 1s → Warning", c, Defender(d => d with { SignatureLastUpdated = T - TimeSpan.FromDays(3) - OneSecond }), warning);
        yield return new("defender.signatures: exactly 7 days → Warning", c, Defender(d => d with { SignatureLastUpdated = T - TimeSpan.FromDays(7) }), warning);
        yield return new("defender.signatures: 7 days + 1s → Fail", c, Defender(d => d with { SignatureLastUpdated = T - TimeSpan.FromDays(7) - OneSecond }), fail);
        yield return new("defender.signatures: null → Fail", c, Defender(d => d with { SignatureLastUpdated = null }), fail);
        yield return new("defender.signatures: in the future (clock skew) → Pass", c, Defender(d => d with { SignatureLastUpdated = T + TimeSpan.FromDays(30) }), pass);
        foreach (var x in DefenderNotPrimaryCases(c))
        {
            yield return x;
        }

        // defender.tamper
        c = new DefenderTamperCheck();
        yield return new("defender.tamper: true → Pass", c, b => b, pass);
        yield return new("defender.tamper: false → Fail", c, Defender(d => d with { IsTamperProtected = false }), fail);
        yield return new("defender.tamper: null → Unknown", c, Defender(d => d with { IsTamperProtected = null }), unknown);
        foreach (var x in DefenderNotPrimaryCases(c))
        {
            yield return x;
        }

        // defender.pua
        c = new DefenderPuaCheck();
        yield return new("defender.pua: 1 → Pass", c, b => b, pass);
        yield return new("defender.pua: 2 (audit) → Warning", c, Defender(d => d with { PuaProtection = 2 }), warning);
        yield return new("defender.pua: 0 → Fail", c, Defender(d => d with { PuaProtection = 0 }), fail);
        yield return new("defender.pua: null → Unknown", c, Defender(d => d with { PuaProtection = null }), unknown);
        yield return new("defender.pua: unexpected value → Unknown", c, Defender(d => d with { PuaProtection = 7 }), unknown);
        foreach (var x in DefenderNotPrimaryCases(c))
        {
            yield return x;
        }

        // defender.cloud
        c = new DefenderCloudCheck();
        yield return new("defender.cloud: 2 → Pass", c, b => b, pass);
        yield return new("defender.cloud: 1 → Pass", c, Defender(d => d with { MapsReporting = 1 }), pass);
        yield return new("defender.cloud: 0 → Warning", c, Defender(d => d with { MapsReporting = 0 }), warning);
        yield return new("defender.cloud: null → Unknown", c, Defender(d => d with { MapsReporting = null }), unknown);
        foreach (var x in DefenderNotPrimaryCases(c))
        {
            yield return x;
        }

        // defender.quick-scan
        c = new DefenderQuickScanCheck();
        yield return new("defender.quick-scan: 1 day → Pass", c, b => b, pass);
        yield return new("defender.quick-scan: exactly 7 days → Pass", c, Defender(d => d with { QuickScanEndTime = T - TimeSpan.FromDays(7) }), pass);
        yield return new("defender.quick-scan: 7 days + 1s → Warning", c, Defender(d => d with { QuickScanEndTime = T - TimeSpan.FromDays(7) - OneSecond }), warning);
        yield return new("defender.quick-scan: exactly 30 days → Warning", c, Defender(d => d with { QuickScanEndTime = T - TimeSpan.FromDays(30) }), warning);
        yield return new("defender.quick-scan: 30 days + 1s → Warning", c, Defender(d => d with { QuickScanEndTime = T - TimeSpan.FromDays(30) - OneSecond }), warning);
        yield return new("defender.quick-scan: never → Warning", c, Defender(d => d with { QuickScanEndTime = null }), warning);
        yield return new("defender.quick-scan: in the future (clock skew) → Pass", c, Defender(d => d with { QuickScanEndTime = T + TimeSpan.FromHours(1) }), pass);
        foreach (var x in DefenderNotPrimaryCases(c))
        {
            yield return x;
        }

        // firewall.profiles
        c = new FirewallProfilesCheck();
        yield return new("firewall.profiles: all on → Pass", c, b => b, pass);
        yield return new("firewall.profiles: public off → Fail", c, b => b.WithFirewall(f => f with
        {
            Profiles = [new("Domain", true, "Block"), new("Private", true, "Block"), new("Public", false, "Block")],
        }), fail, "以下网络的防火墙已关闭：公用网络");
        yield return new("firewall.profiles: all off → Fail", c, b => b.WithFirewall(f => f with
        {
            Profiles = [new("Domain", false, "Allow"), new("Private", false, "Allow"), new("Public", false, "Allow")],
        }), fail, "以下网络的防火墙已关闭：域网络、专用网络、公用网络");
        yield return new("firewall.profiles: profile missing → Unknown", c, b => b.WithFirewall(f => f with
        {
            Profiles = [new("Domain", true, "Block"), new("Private", true, "Block")],
        }), unknown);
        yield return new("firewall.profiles: profile missing and one off → Fail", c, b => b.WithFirewall(f => f with
        {
            Profiles = [new("Domain", true, "Block"), new("Public", false, "Block")],
        }), fail);
        yield return new("firewall.profiles: firewall unavailable → Unknown", c, b => b.WithFirewall(Fact<FirewallFacts>.Unavailable(UnavailableReason)), unknown, UnavailableReason);

        // encryption.system-drive
        c = new EncryptionSystemDriveCheck();
        yield return new("encryption.system-drive: on, professional → Pass", c, Encryption(EncryptionProtection.On), pass);
        yield return new("encryption.system-drive: on, home → Pass", c, Encryption(EncryptionProtection.On, "Core"), pass);
        yield return new("encryption.system-drive: off, professional → Fail", c, Encryption(EncryptionProtection.Off), fail);
        yield return new("encryption.system-drive: off, enterprise → Fail", c, Encryption(EncryptionProtection.Off, "Enterprise"), fail);
        yield return new("encryption.system-drive: off, home (Core) → Warning", c, Encryption(EncryptionProtection.Off, "Core"), warning);
        yield return new("encryption.system-drive: off, home (CoreSingleLanguage) → Warning", c, Encryption(EncryptionProtection.Off, "CoreSingleLanguage"), warning);
        yield return new("encryption.system-drive: protection unknown → Unknown", c, Encryption(EncryptionProtection.Unknown), unknown);
        yield return new("encryption.system-drive: encryption unavailable → Unknown", c, b => b.WithEncryption(Fact<EncryptionFacts>.Unavailable(UnavailableReason)), unknown, UnavailableReason);
        yield return new("encryption.system-drive: off and os unavailable → Unknown", c, b => b
            .WithEncryption(e => e with { SystemDriveProtection = EncryptionProtection.Off })
            .WithOs(Fact<OsFacts>.Unavailable(UnavailableReason)), unknown, UnavailableReason);
        yield return new("encryption.system-drive: on and os unavailable → Pass", c, b => b.WithOs(Fact<OsFacts>.Unavailable(UnavailableReason)), pass);

        // updates.recent
        c = new UpdatesRecentCheck();
        yield return new("updates.recent: 10 days → Pass", c, b => b, pass);
        yield return new("updates.recent: exactly 35 days → Pass", c, Updates(u => u with { LastHotfixInstalledOn = T - TimeSpan.FromDays(35) }), pass);
        yield return new("updates.recent: 35 days + 1s → Warning", c, Updates(u => u with { LastHotfixInstalledOn = T - TimeSpan.FromDays(35) - OneSecond }), warning);
        yield return new("updates.recent: exactly 60 days → Warning", c, Updates(u => u with { LastHotfixInstalledOn = T - TimeSpan.FromDays(60) }), warning);
        yield return new("updates.recent: 60 days + 1s → Fail", c, Updates(u => u with { LastHotfixInstalledOn = T - TimeSpan.FromDays(60) - OneSecond }), fail);
        yield return new("updates.recent: null → Fail", c, Updates(u => u with { LastHotfixInstalledOn = null }), fail);
        yield return new("updates.recent: in the future (clock skew) → Pass", c, Updates(u => u with { LastHotfixInstalledOn = T + TimeSpan.FromDays(1) }), pass);
        yield return new("updates.recent: updates unavailable → Unknown", c, UpdatesUnavailable(), unknown, UnavailableReason);

        // updates.service
        c = new UpdatesServiceCheck();
        yield return new("updates.service: manual → Pass", c, b => b, pass);
        yield return new("updates.service: automatic → Pass", c, Updates(u => u with { UpdateServiceStartType = "Automatic" }), pass);
        yield return new("updates.service: disabled → Fail", c, Updates(u => u with { UpdateServiceStartType = "Disabled" }), fail);
        yield return new("updates.service: updates unavailable → Unknown", c, UpdatesUnavailable(), unknown, UnavailableReason);

        // accounts.daily-standard
        c = new AccountsDailyStandardCheck();
        yield return new("accounts.daily-standard: standard user → Pass", c, b => b, pass);
        yield return new("accounts.daily-standard: administrator → Fail", c, Accounts(a => a with { ConsoleUserIsAdministrator = true }), fail);
        yield return new("accounts.daily-standard: nobody logged on → NotApplicable", c, Accounts(a => a with { ConsoleUserName = null, ConsoleUserIsAdministrator = null }), na);
        yield return new("accounts.daily-standard: accounts unavailable → Unknown", c, AccountsUnavailable(), unknown, UnavailableReason);

        // accounts.builtin-admin
        c = new AccountsBuiltinAdminCheck();
        yield return new("accounts.builtin-admin: disabled → Pass", c, b => b, pass);
        yield return new("accounts.builtin-admin: enabled → Warning", c, Accounts(a => a with { BuiltinAdministratorEnabled = true }), warning);
        yield return new("accounts.builtin-admin: accounts unavailable → Unknown", c, AccountsUnavailable(), unknown, UnavailableReason);

        // accounts.guest
        c = new AccountsGuestCheck();
        yield return new("accounts.guest: disabled → Pass", c, b => b, pass);
        yield return new("accounts.guest: enabled → Fail", c, Accounts(a => a with { GuestEnabled = true }), fail);
        yield return new("accounts.guest: accounts unavailable → Unknown", c, AccountsUnavailable(), unknown, UnavailableReason);

        // boot.secure-boot
        c = new BootSecureBootCheck();
        yield return new("boot.secure-boot: true → Pass", c, b => b, pass);
        yield return new("boot.secure-boot: false → Fail", c, b => b.WithSecureBoot(s => s with { UefiSecureBootEnabled = false }), fail);
        yield return new("boot.secure-boot: null (legacy BIOS) → Warning", c, b => b.WithSecureBoot(s => s with { UefiSecureBootEnabled = null }), warning, "传统 BIOS 启动，不支持安全启动");
        yield return new("boot.secure-boot: secure boot unavailable → Unknown", c, b => b.WithSecureBoot(Fact<SecureBootFacts>.Unavailable(UnavailableReason)), unknown, UnavailableReason);

        // hardening.uac
        c = new HardeningUacCheck();
        yield return new("hardening.uac: default (5, secure desktop) → Pass", c, b => b, pass);
        yield return new("hardening.uac: 1 with secure desktop → Pass", c, Uac(true, 1, true), pass);
        yield return new("hardening.uac: 2 with secure desktop → Pass", c, Uac(true, 2, true), pass);
        yield return new("hardening.uac: 3 → Warning", c, Uac(true, 3, true), warning);
        yield return new("hardening.uac: 4 → Warning", c, Uac(true, 4, true), warning);
        yield return new("hardening.uac: 5 without secure desktop → Warning", c, Uac(true, 5, false), warning);
        yield return new("hardening.uac: 0 → Fail", c, Uac(true, 0, true), fail);
        yield return new("hardening.uac: disabled → Fail", c, Uac(false, 5, true), fail);
        yield return new("hardening.uac: hardening unavailable → Unknown", c, HardeningUnavailable(), unknown, UnavailableReason);

        // hardening.smartscreen
        c = new HardeningSmartScreenCheck();
        yield return new("hardening.smartscreen: true → Pass", c, b => b, pass);
        yield return new("hardening.smartscreen: null (default) → Pass", c, Hardening(h => h with { SmartScreenEnabled = null }), pass);
        yield return new("hardening.smartscreen: false → Fail", c, Hardening(h => h with { SmartScreenEnabled = false }), fail);
        yield return new("hardening.smartscreen: hardening unavailable → Unknown", c, HardeningUnavailable(), unknown, UnavailableReason);

        // hardening.autorun
        c = new HardeningAutorunCheck();
        yield return new("hardening.autorun: disabled for all drives → Pass", c, b => b, pass);
        yield return new("hardening.autorun: not disabled → Warning", c, Hardening(h => h with { AutoRunDisabledForAllDrives = false }), warning);
        yield return new("hardening.autorun: hardening unavailable → Unknown", c, HardeningUnavailable(), unknown, UnavailableReason);

        // hardening.smb1
        c = new HardeningSmb1Check();
        yield return new("hardening.smb1: false → Pass", c, b => b, pass);
        yield return new("hardening.smb1: true → Fail", c, Hardening(h => h with { Smb1ServerEnabled = true }), fail);
        yield return new("hardening.smb1: null → Unknown", c, Hardening(h => h with { Smb1ServerEnabled = null }), unknown);
        yield return new("hardening.smb1: hardening unavailable → Unknown", c, HardeningUnavailable(), unknown, UnavailableReason);

        // hardening.remote-desktop
        c = new HardeningRemoteDesktopCheck();
        yield return new("hardening.remote-desktop: off → Pass", c, b => b, pass);
        yield return new("hardening.remote-desktop: on → Warning", c, Hardening(h => h with { RemoteDesktopEnabled = true }), warning, "远程桌面已开启。如不需要远程连接，建议关闭");
        yield return new("hardening.remote-desktop: hardening unavailable → Unknown", c, HardeningUnavailable(), unknown, UnavailableReason);
    }

    private sealed record RuleCase(
        string Name,
        IComplianceCheck Check,
        Func<FactsBuilder, FactsBuilder> Arrange,
        ComplianceStatus Expected,
        string? ExpectedDetail = null);
}
