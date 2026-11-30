namespace Bulwark.Contracts;

/// <summary>自启动位置的种类（ADR-0011 §1）。</summary>
public enum AutostartKindValue
{
    RegistryRun,
    RegistryRunOnce,
    PolicyRun,
    StartupFolder,
    Service,
    Driver,
    ScheduledTask,
    Winlogon,
    ImageHijack,
    AppInitDlls,
}
