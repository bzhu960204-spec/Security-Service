using Bulwark.Platform.Windows.Security;

using Microsoft.Extensions.Logging;

namespace Bulwark.Cli.Admin;

/// <summary>管理员命令（以及同组的只读命令）用到的系统能力；测试中全部替换。</summary>
internal sealed record AdminCommandContext
{
    public required IElevationInfo Elevation { get; init; }

    public required ICliConnectionFactory Connections { get; init; }

    public required TextWriter Output { get; init; }

    public required TextWriter Error { get; init; }

    /// <summary>--dev：连接开发环境的服务。</summary>
    public required bool Development { get; init; }

    public required ILogger Logger { get; init; }
}
