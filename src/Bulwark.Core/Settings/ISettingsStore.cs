namespace Bulwark.Core.Settings;

public interface ISettingsStore
{
    /// <summary>键不存在时返回 default。</summary>
    Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken);

    /// <param name="updatedBy">操作者 SID；系统写入时为 null。</param>
    Task SetAsync<T>(string key, T value, string? updatedBy, CancellationToken cancellationToken);

    /// <returns>键存在并被删除时为 true。</returns>
    Task<bool> RemoveAsync(string key, CancellationToken cancellationToken);
}
