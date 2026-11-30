namespace Bulwark.Platform.Windows.Services;

/// <summary>Windows 服务管理。创建、删除、启动、停止需要已提权。</summary>
public interface IServiceManager
{
    /// <summary>服务不存在时返回 null。</summary>
    Task<ServiceDetails?> QueryAsync(string serviceName, CancellationToken cancellationToken);

    /// <summary>创建服务并设置描述和失败恢复。</summary>
    Task CreateAsync(ServiceCreationSpec spec, CancellationToken cancellationToken);

    Task DeleteAsync(string serviceName, CancellationToken cancellationToken);

    /// <summary>启动并等待进入 Running；超时抛出 <see cref="TimeoutException"/>。</summary>
    Task StartAsync(string serviceName, TimeSpan timeout, CancellationToken cancellationToken);

    /// <summary>停止并等待进入 Stopped（已停止则直接返回）；超时抛出 <see cref="TimeoutException"/>。</summary>
    Task StopAsync(string serviceName, TimeSpan timeout, CancellationToken cancellationToken);
}
