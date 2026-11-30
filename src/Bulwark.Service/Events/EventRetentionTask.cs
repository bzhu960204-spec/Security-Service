using Bulwark.Core.Events;
using Bulwark.Core.Retention;
using Bulwark.Core.Settings;

using Microsoft.Extensions.Logging;

namespace Bulwark.Service.Events;

/// <summary>events 表的保留规则（ADR-0009 §2.3）：audit 类别单独保留；行数上限不删除 audit。</summary>
internal sealed partial class EventRetentionTask(
    IEventStore store,
    ISettingsStore settings,
    ILogger<EventRetentionTask> logger) : IRetentionTask
{
    internal const string RetentionDaysKey = "storage.events.retention_days";
    internal const string AuditRetentionDaysKey = "storage.events.audit_retention_days";
    internal const string MaxRowsKey = "storage.events.max_rows";

    internal const int DefaultRetentionDays = 90;
    internal const int DefaultAuditRetentionDays = 365;
    internal const long DefaultMaxRows = 1_000_000;

    public string Name => "events";

    public async Task<long> PruneAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var retentionDays = await ReadPositiveAsync(RetentionDaysKey, DefaultRetentionDays, cancellationToken).ConfigureAwait(false);
        var auditRetentionDays = await ReadPositiveAsync(AuditRetentionDaysKey, DefaultAuditRetentionDays, cancellationToken).ConfigureAwait(false);
        var maxRows = await ReadPositiveAsync(MaxRowsKey, DefaultMaxRows, cancellationToken).ConfigureAwait(false);

        var deleted = await store.PruneCategoryAsync(EventCategories.Audit, now.AddDays(-auditRetentionDays), cancellationToken).ConfigureAwait(false);
        deleted += await store.PruneAsync(now.AddDays(-retentionDays), maxRows, [EventCategories.Audit], cancellationToken).ConfigureAwait(false);
        return deleted;
    }

    // 未设置、无法读取或不是正数时使用默认值：保留规则出错不能变成“全部删除”
    private async Task<long> ReadPositiveAsync(string key, long defaultValue, CancellationToken cancellationToken)
    {
        try
        {
            if (await settings.GetAsync<long?>(key, cancellationToken).ConfigureAwait(false) is not { } value)
            {
                return defaultValue;
            }

            if (value > 0)
            {
                return value;
            }

            LogInvalidSetting(key, defaultValue);
            return defaultValue;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogSettingReadFailed(ex, key, defaultValue);
            return defaultValue;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Setting {Key} must be a positive number; using {Default}")]
    private partial void LogInvalidSetting(string key, long @default);

    [LoggerMessage(Level = LogLevel.Error, Message = "Setting {Key} could not be read; using {Default}")]
    private partial void LogSettingReadFailed(Exception exception, string key, long @default);
}
