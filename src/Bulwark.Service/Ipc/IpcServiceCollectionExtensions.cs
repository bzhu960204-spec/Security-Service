using Bulwark.Core.Diagnostics;

using Microsoft.Extensions.DependencyInjection;

namespace Bulwark.Service.Ipc;

internal static class IpcServiceCollectionExtensions
{
    public static IServiceCollection AddBulwarkIpc(this IServiceCollection services)
    {
        services.AddSingleton(new IpcOptions());
        services.AddSingleton<ServiceClock>();
        services.AddSingleton<RpcCallContext>();
        services.AddSingleton<ICorrelationContext>(sp => sp.GetRequiredService<RpcCallContext>());
        services.AddSingleton<NotificationHub>();
        services.AddSingleton<INotificationPublisher>(sp => sp.GetRequiredService<NotificationHub>());
        services.AddSingleton<ConnectionHandler>();
        services.AddHostedService<PipeServerHost>();
        return services;
    }
}
