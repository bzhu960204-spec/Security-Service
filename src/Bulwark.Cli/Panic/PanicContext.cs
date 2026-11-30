using Bulwark.Core.Safety;
using Bulwark.Platform.Windows.Security;

using Microsoft.Extensions.Logging;

namespace Bulwark.Cli.Panic;

/// <summary>panic 命令用到的系统能力；测试中全部替换。</summary>
internal sealed record PanicContext
{
    public required IElevationInfo Elevation { get; init; }

    public required IPanicFlagStore Flag { get; init; }

    public required IDataRootProvisioner DataRoot { get; init; }

    public required IAdminPanicClient Client { get; init; }

    /// <summary>%ProgramData%\Bulwark</summary>
    public required string DataRootPath { get; init; }

    /// <summary>%ProgramData%\Bulwark\config</summary>
    public required string MachineConfigDirectory { get; init; }

    public required TimeProvider TimeProvider { get; init; }

    public required ILogger Logger { get; init; }
}
