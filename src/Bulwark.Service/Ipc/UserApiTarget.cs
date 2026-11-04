using Bulwark.Contracts;
using Bulwark.Core;

using Microsoft.Extensions.Hosting;

namespace Bulwark.Service.Ipc;

internal sealed class UserApiTarget(CallerContext caller, IHostEnvironment environment, ServiceClock clock) : IUserApi
{
    public Task<ServerInfo> GetServerInfoAsync(CancellationToken cancellationToken) =>
        Task.FromResult(new ServerInfo
        {
            ProductVersion = ProductInfo.Version,
            ApiVersion = ApiInfo.Version,
            Environment = environment.EnvironmentName,
            StartedAtUtc = clock.StartedAtUtc,
            UptimeSeconds = (long)clock.Uptime.TotalSeconds,
        });

    public Task<CallerInfo> WhoAmIAsync(CancellationToken cancellationToken) =>
        Task.FromResult(new CallerInfo
        {
            UserName = caller.UserName,
            UserSid = caller.UserSid,
            IsElevatedAdministrator = caller.IsElevatedAdministrator,
            IsLocalSystem = caller.IsLocalSystem,
            ProcessId = caller.ProcessId,
            Channel = caller.Channel.ToString(),
        });
}
