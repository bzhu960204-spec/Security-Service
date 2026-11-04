using Microsoft.Extensions.DependencyInjection;

namespace Bulwark.Service.Ipc;

internal static class IpcServiceCollectionExtensions
{
    public static IServiceCollection AddBulwarkIpc(this IServiceCollection services)
    {
        services.AddSingleton(new IpcOptions());
        services.AddSingleton<ServiceClock>();
        services.AddSingleton<ConnectionHandler>();
        services.AddHostedService<PipeServerHost>();
        return services;
    }
}
