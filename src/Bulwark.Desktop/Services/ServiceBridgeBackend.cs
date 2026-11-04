using Bulwark.Contracts;
using Bulwark.Desktop.Bridge;

namespace Bulwark.Desktop.Services;

/// <summary>生产环境的桥接后端：读取连接管理器的当前状态。</summary>
internal sealed class ServiceBridgeBackend : IBridgeBackend
{
    private readonly ServiceConnectionManager _connection;
    private readonly string _desktopVersion;
    private readonly string _environment;

    public ServiceBridgeBackend(ServiceConnectionManager connection, string desktopVersion, string environment)
    {
        ArgumentNullException.ThrowIfNull(connection);
        _connection = connection;
        _desktopVersion = desktopVersion;
        _environment = environment;
    }

    public IUserApi? UserApi => _connection.CurrentUserApi;

    public ShellInfo GetShellInfo() => new(_desktopVersion, _environment, _connection.IsConnected);
}
