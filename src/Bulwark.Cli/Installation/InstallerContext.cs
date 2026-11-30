using Bulwark.Cli.Panic;
using Bulwark.Cli.Status;
using Bulwark.Platform.Windows.Diagnostics;
using Bulwark.Platform.Windows.Security;
using Bulwark.Platform.Windows.Services;

using Microsoft.Extensions.Logging;

namespace Bulwark.Cli.Installation;

/// <summary>install / uninstall 用到的系统能力。全部是接口，测试中用 NSubstitute 替换，不触碰真实系统。</summary>
internal sealed record InstallerContext
{
    public required IElevationInfo Elevation { get; init; }

    public required IServiceManager Services { get; init; }

    public required IDataRootProvisioner DataRoot { get; init; }

    public required IEventLogSourceManager EventLogSources { get; init; }

    public required IFileDeployer Files { get; init; }

    public required IServerInfoProbe ServerInfo { get; init; }

    /// <summary>卸载前通过管理员管道触发紧急开关，撤销壁垒做过的全部改动（T0.12）。</summary>
    public required IAdminPanicClient Panic { get; init; }

    public required InstallLayout Layout { get; init; }

    public required TimeProvider TimeProvider { get; init; }

    public required ILogger Logger { get; init; }
}
