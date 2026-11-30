using Bulwark.Core.Compliance.Facts;

namespace Bulwark.Platform.Windows.Compliance;

/// <summary>UAC、SmartScreen、自动运行、SMBv1、远程桌面的注册表设置（ADR-0010 §2 表格中的来源与缺省值）。</summary>
internal sealed class HardeningFactCollector : IFactCollector<HardeningFacts>
{
    private const string SystemPolicies = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System";
    private const string SmartScreenPolicy = @"SOFTWARE\Policies\Microsoft\Windows\System";
    private const string ExplorerKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer";
    private const string ExplorerPolicies = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer";
    private const string LanmanServerParameters = @"SYSTEM\CurrentControlSet\Services\LanmanServer\Parameters";
    private const string Smb1ClientService = @"SYSTEM\CurrentControlSet\Services\mrxsmb10";
    private const string TerminalServer = @"SYSTEM\CurrentControlSet\Control\Terminal Server";

    private const int AllDrivesAutoRunDisabled = 0xFF;
    private const int ServiceDisabled = 4;

    public string FailureReason => "无法读取系统加固设置";

    public Task<Fact<HardeningFacts>> CollectAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Fact<HardeningFacts>.Of(new HardeningFacts
        {
            UacEnabled = (LocalMachineRegistry.GetDword(SystemPolicies, "EnableLUA") ?? 1) != 0,
            ConsentPromptBehaviorAdmin = LocalMachineRegistry.GetDword(SystemPolicies, "ConsentPromptBehaviorAdmin") ?? 5,
            PromptOnSecureDesktop = (LocalMachineRegistry.GetDword(SystemPolicies, "PromptOnSecureDesktop") ?? 1) != 0,
            SmartScreenEnabled = InterpretSmartScreen(
                LocalMachineRegistry.GetDword(SmartScreenPolicy, "EnableSmartScreen"),
                LocalMachineRegistry.GetValue(ExplorerKey, "SmartScreenEnabled") as string),
            AutoRunDisabledForAllDrives = LocalMachineRegistry.GetDword(ExplorerPolicies, "NoDriveTypeAutoRun") == AllDrivesAutoRunDisabled,
            Smb1ServerEnabled = InterpretSmb1(
                LocalMachineRegistry.GetDword(LanmanServerParameters, "SMB1"),
                LocalMachineRegistry.KeyExists(Smb1ClientService),
                LocalMachineRegistry.GetDword(Smb1ClientService, "Start")),
            RemoteDesktopEnabled = LocalMachineRegistry.GetDword(TerminalServer, "fDenyTSConnections") == 0,
        }));

    /// <summary>先看策略，再看资源管理器设置（"Off" 为关闭）；都没有 → null（Windows 默认开启）。</summary>
    internal static bool? InterpretSmartScreen(int? policy, string? explorerSetting) =>
        policy is { } p ? p != 0
        : explorerSetting is null ? null
        : !string.Equals(explorerSetting, "Off", StringComparison.OrdinalIgnoreCase);

    /// <summary>有 SMB1 值时按值；没有时：mrxsmb10 不存在或已禁用 → false，否则无法确定 → null。</summary>
    internal static bool? InterpretSmb1(int? smb1Value, bool clientServiceExists, int? clientServiceStart) =>
        smb1Value is { } v ? v != 0
        : !clientServiceExists || clientServiceStart == ServiceDisabled ? false
        : null;
}
