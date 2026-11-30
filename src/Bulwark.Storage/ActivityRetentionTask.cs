using Bulwark.Core.Retention;
using Bulwark.Core.Settings;

using Dapper;

using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace Bulwark.Storage;

/// <summary>
/// 行为日志的保留规则（ADR-0012 §3）：超过 activity.retention_days 天的记录删除；每张表超过 activity.max_rows 行时
/// 从最旧的开始删除。分批删除（每批一个短事务），避免长时间阻塞写入（ADR-0009 §2.3）。
/// </summary>
public sealed partial class ActivityRetentionTask(
    SqliteConnectionFactory connectionFactory,
    ISettingsStore settings,
    ILogger<ActivityRetentionTask> logger) : IRetentionTask
{
    public const string RetentionDaysKey = "activity.retention_days";
    public const string MaxRowsKey = "activity.max_rows";

    public const int DefaultRetentionDays = 30;
    public const long DefaultMaxRows = 2_000_000;

    internal const long BatchSize = 5000;

    // 表名是代码中的常量，不来自外部输入
    private static readonly TableSql[] Tables =
    [
        new(
            "DELETE FROM process_activity WHERE id IN (SELECT id FROM process_activity WHERE occurred_at < @OlderThan ORDER BY id LIMIT @Batch);",
            "SELECT COUNT(*) FROM process_activity;",
            "DELETE FROM process_activity WHERE id IN (SELECT id FROM process_activity ORDER BY id LIMIT @Batch);"),
        new(
            "DELETE FROM network_activity WHERE id IN (SELECT id FROM network_activity WHERE occurred_at < @OlderThan ORDER BY id LIMIT @Batch);",
            "SELECT COUNT(*) FROM network_activity;",
            "DELETE FROM network_activity WHERE id IN (SELECT id FROM network_activity ORDER BY id LIMIT @Batch);"),
    ];

    public string Name => "activity";

    public async Task<long> PruneAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var retentionDays = await ReadPositiveAsync(RetentionDaysKey, DefaultRetentionDays, cancellationToken).ConfigureAwait(false);
        var maxRows = await ReadPositiveAsync(MaxRowsKey, DefaultMaxRows, cancellationToken).ConfigureAwait(false);
        var olderThan = UnixMillis.ToUnixMs(now.AddDays(-retentionDays));

        await using var connection = await connectionFactory.OpenAsync(cancellationToken).ConfigureAwait(false);
        long deleted = 0;
        foreach (var table in Tables)
        {
            deleted += await DeleteInBatchesAsync(connection, table.DeleteOlderThan, olderThan, long.MaxValue, cancellationToken).ConfigureAwait(false);

            var remaining = await connection.ExecuteScalarAsync<long>(new CommandDefinition(table.Count, cancellationToken: cancellationToken)).ConfigureAwait(false);
            if (remaining > maxRows)
            {
                deleted += await DeleteInBatchesAsync(connection, table.DeleteOldest, null, remaining - maxRows, cancellationToken).ConfigureAwait(false);
            }
        }

        return deleted;
    }

    private static async Task<long> DeleteInBatchesAsync(
        SqliteConnection connection,
        string sql,
        long? olderThan,
        long limit,
        CancellationToken cancellationToken)
    {
        long deleted = 0;
        while (deleted < limit)
        {
            var affected = await connection.ExecuteAsync(new CommandDefinition(
                sql,
                new { OlderThan = olderThan, Batch = Math.Min(BatchSize, limit - deleted) },
                cancellationToken: cancellationToken)).ConfigureAwait(false);
            deleted += affected;
            if (affected == 0)
            {
                break;
            }
        }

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

    private sealed record TableSql(string DeleteOlderThan, string Count, string DeleteOldest);
}
