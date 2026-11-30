using Bulwark.Contracts;
using Bulwark.Desktop.AdminCommands;
using Bulwark.Desktop.Bridge;
using Bulwark.Desktop.Notifications;

namespace Bulwark.Desktop.Services;

/// <summary>生产环境的桥接后端：读取连接管理器的当前状态；管理员命令交给 <see cref="AdminCommandService"/>；本地设置交给 <see cref="IDesktopPreferencesStore"/>。</summary>
internal sealed class ServiceBridgeBackend : IBridgeBackend
{
    private readonly ServiceConnectionManager _connection;
    private readonly AdminCommandService _adminCommands;
    private readonly IDesktopPreferencesStore _preferences;
    private readonly string _desktopVersion;
    private readonly string _environment;

    public ServiceBridgeBackend(
        ServiceConnectionManager connection,
        AdminCommandService adminCommands,
        IDesktopPreferencesStore preferences,
        string desktopVersion,
        string environment)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(adminCommands);
        ArgumentNullException.ThrowIfNull(preferences);
        _connection = connection;
        _adminCommands = adminCommands;
        _preferences = preferences;
        _desktopVersion = desktopVersion;
        _environment = environment;
    }

    public IUserApi? UserApi => _connection.CurrentUserApi;

    public ShellInfo GetShellInfo() => new(_desktopVersion, _environment, _connection.IsConnected);

    public Task<AdminCommandResult> RunAdminCommandAsync(AdminCommandRequest request, CancellationToken cancellationToken) =>
        _adminCommands.RunAsync(request, cancellationToken);

    public Task<DesktopPreferences> GetPreferencesAsync(CancellationToken cancellationToken) =>
        _preferences.GetAsync(cancellationToken);

    public async Task<DesktopPreferences> SetPreferencesAsync(DesktopPreferences preferences, CancellationToken cancellationToken)
    {
        await _preferences.SetAsync(preferences, cancellationToken).ConfigureAwait(false);
        return await _preferences.GetAsync(cancellationToken).ConfigureAwait(false);
    }
}
