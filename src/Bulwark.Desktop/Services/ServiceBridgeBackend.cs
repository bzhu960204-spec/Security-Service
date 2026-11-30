using Bulwark.Contracts;
using Bulwark.Desktop.AdminCommands;
using Bulwark.Desktop.Bridge;

namespace Bulwark.Desktop.Services;

/// <summary>生产环境的桥接后端：读取连接管理器的当前状态；管理员命令交给 <see cref="AdminCommandService"/>。</summary>
internal sealed class ServiceBridgeBackend : IBridgeBackend
{
    private readonly ServiceConnectionManager _connection;
    private readonly AdminCommandService _adminCommands;
    private readonly string _desktopVersion;
    private readonly string _environment;

    public ServiceBridgeBackend(
        ServiceConnectionManager connection,
        AdminCommandService adminCommands,
        string desktopVersion,
        string environment)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(adminCommands);
        _connection = connection;
        _adminCommands = adminCommands;
        _desktopVersion = desktopVersion;
        _environment = environment;
    }

    public IUserApi? UserApi => _connection.CurrentUserApi;

    public ShellInfo GetShellInfo() => new(_desktopVersion, _environment, _connection.IsConnected);

    public Task<AdminCommandResult> RunAdminCommandAsync(AdminCommandRequest request, CancellationToken cancellationToken) =>
        _adminCommands.RunAsync(request, cancellationToken);
}
