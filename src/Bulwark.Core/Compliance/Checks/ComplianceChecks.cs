namespace Bulwark.Core.Compliance.Checks;

/// <summary>ADR-0010 §4 的全部检查规则（Service 注册时使用）。规则无状态，实例可以共享。</summary>
public static class ComplianceChecks
{
    public static IReadOnlyList<IComplianceCheck> All { get; } = Array.AsReadOnly<IComplianceCheck>(
    [
        new DefenderActiveCheck(),
        new DefenderRealtimeCheck(),
        new DefenderSignaturesCheck(),
        new DefenderTamperCheck(),
        new DefenderPuaCheck(),
        new DefenderCloudCheck(),
        new DefenderQuickScanCheck(),
        new FirewallProfilesCheck(),
        new EncryptionSystemDriveCheck(),
        new UpdatesRecentCheck(),
        new UpdatesServiceCheck(),
        new AccountsDailyStandardCheck(),
        new AccountsBuiltinAdminCheck(),
        new AccountsGuestCheck(),
        new BootSecureBootCheck(),
        new HardeningUacCheck(),
        new HardeningSmartScreenCheck(),
        new HardeningAutorunCheck(),
        new HardeningSmb1Check(),
        new HardeningRemoteDesktopCheck(),
    ]);
}
