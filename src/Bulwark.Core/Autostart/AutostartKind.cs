namespace Bulwark.Core.Autostart;

/// <summary>自启动位置的种类（ADR-0011 §1、§2.1）。</summary>
public enum AutostartKind
{
    /// <summary>...\CurrentVersion\Run（含 WOW6432Node）。</summary>
    RegistryRun,

    /// <summary>...\CurrentVersion\RunOnce。</summary>
    RegistryRunOnce,

    /// <summary>...\Policies\Explorer\Run。</summary>
    PolicyRun,

    /// <summary>开始菜单“启动”文件夹。</summary>
    StartupFolder,

    /// <summary>Win32 服务（自有进程 / 共享进程）。</summary>
    Service,

    /// <summary>内核驱动、文件系统驱动。</summary>
    Driver,

    /// <summary>计划任务（只收集有开机 / 登录 / 空闲 / 定时 / 事件触发器的任务）。</summary>
    ScheduledTask,

    /// <summary>Winlogon Shell / Userinit。</summary>
    Winlogon,

    /// <summary>Image File Execution Options 的 Debugger。</summary>
    ImageHijack,

    /// <summary>AppInit_DLLs。</summary>
    AppInitDlls,
}
