using Bulwark.Core.Settings;

namespace Bulwark.Service.Degraded;

/// <summary>降级模式：读取一律返回默认值，写入丢弃。</summary>
internal sealed class NullSettingsStore : ISettingsStore
{
    public Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken) => Task.FromResult(default(T));

    public Task SetAsync<T>(string key, T value, string? updatedBy, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task<bool> RemoveAsync(string key, CancellationToken cancellationToken) => Task.FromResult(false);
}
