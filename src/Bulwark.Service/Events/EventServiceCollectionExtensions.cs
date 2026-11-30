using Bulwark.Core.Events;
using Bulwark.Core.Retention;
using Bulwark.Service.Ipc;

using Microsoft.Extensions.DependencyInjection;

namespace Bulwark.Service.Events;

internal static class EventServiceCollectionExtensions
{
    /// <summary>
    /// 缓冲发布器、泵、数据保留，并把已注册的 <see cref="IEventStore"/> 包装为 <see cref="NotifyingEventStore"/>。
    /// 必须在存储（真实或降级）注册之后调用。
    /// </summary>
    public static IServiceCollection AddEventPipeline(this IServiceCollection services)
    {
        DecorateEventStore(services);

        services.AddSingleton<BufferedEventPublisher>();
        services.AddSingleton<IEventPublisher>(sp => sp.GetRequiredService<BufferedEventPublisher>());
        services.AddHostedService<EventPublisherPump>();

        services.AddSingleton<IRetentionTask, EventRetentionTask>();
        services.AddHostedService<RetentionService>();
        return services;
    }

    private static void DecorateEventStore(IServiceCollection services)
    {
        var inner = services.LastOrDefault(d => d.ServiceType == typeof(IEventStore))
            ?? throw new InvalidOperationException("An IEventStore must be registered before the event pipeline.");
        services.Remove(inner);
        services.AddSingleton<IEventStore>(sp => new NotifyingEventStore(
            CreateInner(sp, inner),
            sp.GetRequiredService<INotificationPublisher>()));
    }

    private static IEventStore CreateInner(IServiceProvider services, ServiceDescriptor descriptor) => descriptor switch
    {
        { ImplementationInstance: IEventStore instance } => instance,
        { ImplementationFactory: { } factory } => (IEventStore)factory(services),
        { ImplementationType: { } type } => (IEventStore)ActivatorUtilities.CreateInstance(services, type),
        _ => throw new InvalidOperationException("Unsupported IEventStore registration."),
    };
}
