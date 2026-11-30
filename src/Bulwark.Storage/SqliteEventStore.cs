using System.Data.Common;
using System.Globalization;

using Bulwark.Core.Events;
using Bulwark.Core.Safety;

using Dapper;

namespace Bulwark.Storage;

public sealed class SqliteEventStore(SqliteConnectionFactory connectionFactory) : IEventStore
{
    private const int MaxLimit = 1000;
    private const long PruneBatchSize = 5000;

    private const string InsertSql = """
        INSERT INTO events (occurred_at, category, kind, severity, feature, effective_mode, outcome,
                            subject, summary, data_json, correlation_id, actor_sid)
        VALUES (@OccurredAt, @Category, @Kind, @Severity, @Feature, @EffectiveMode, @Outcome,
                @Subject, @Summary, @DataJson, @CorrelationId, @ActorSid);
        """;

    // 过滤条件全部是参数；固定文本，不含任何外部输入
    private const string QuerySql = """
        SELECT id AS Id, occurred_at AS OccurredAt, category AS Category, kind AS Kind, severity AS Severity,
               feature AS Feature, effective_mode AS EffectiveMode, outcome AS Outcome, subject AS Subject,
               summary AS Summary, data_json AS DataJson, correlation_id AS CorrelationId, actor_sid AS ActorSid
        FROM events
        WHERE (@From IS NULL OR occurred_at >= @From)
          AND (@To IS NULL OR occurred_at <= @To)
          AND (@Category IS NULL OR category = @Category)
          AND (@MinSeverity IS NULL OR severity >= @MinSeverity)
          AND (@BeforeId IS NULL OR id < @BeforeId)
        ORDER BY id DESC
        LIMIT @Limit;
        """;

    public async Task AppendAsync(IReadOnlyList<SecurityEvent> events, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(events);
        if (events.Count == 0)
        {
            return;
        }

        var parameters = events.Select(e => new
        {
            OccurredAt = UnixMillis.ToUnixMs(e.OccurredAt),
            e.Category,
            e.Kind,
            Severity = (int)e.Severity,
            Feature = e.Feature?.Value,
            EffectiveMode = e.EffectiveMode?.ToString(),
            Outcome = e.Outcome.ToString(),
            e.Subject,
            e.Summary,
            e.DataJson,
            e.CorrelationId,
            e.ActorSid,
        }).ToList();

        await using var connection = await connectionFactory.OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(InsertSql, parameters, transaction, cancellationToken: cancellationToken));
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<SecurityEvent>> QueryAsync(EventQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentOutOfRangeException.ThrowIfLessThan(query.Limit, 1, nameof(query.Limit));

        var parameters = new
        {
            From = query.From is { } from ? UnixMillis.ToUnixMs(from) : (long?)null,
            To = query.To is { } to ? UnixMillis.ToUnixMs(to) : (long?)null,
            query.Category,
            MinSeverity = query.MinSeverity is { } min ? (int)min : (int?)null,
            query.BeforeId,
            Limit = Math.Min(query.Limit, MaxLimit),
        };

        await using var connection = await connectionFactory.OpenAsync(cancellationToken);
        var rows = await connection.QueryAsync<EventRow>(new CommandDefinition(QuerySql, parameters, cancellationToken: cancellationToken));
        return rows.Select(ToEvent).ToList();
    }

    public async Task<EventCounts> CountAsync(DateTimeOffset from, CancellationToken cancellationToken)
    {
        var parameters = new { From = UnixMillis.ToUnixMs(from) };

        await using var connection = await connectionFactory.OpenAsync(cancellationToken);
        var categories = new Dictionary<string, long>(StringComparer.Ordinal);
        var severities = new Dictionary<EventSeverity, long>();

        // 手动读取：结果为空时 SQLite 无法给出 COUNT(*) 的列类型，按类型映射的物化会失败
        await using (var reader = await connection.ExecuteReaderAsync(new CommandDefinition(
            "SELECT category, COUNT(*) FROM events WHERE occurred_at >= @From GROUP BY category;",
            parameters,
            cancellationToken: cancellationToken)))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                categories[reader.GetString(0)] = reader.GetInt64(1);
            }
        }

        await using (var reader = await connection.ExecuteReaderAsync(new CommandDefinition(
            "SELECT severity, COUNT(*) FROM events WHERE occurred_at >= @From GROUP BY severity;",
            parameters,
            cancellationToken: cancellationToken)))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                severities[(EventSeverity)reader.GetInt64(0)] = reader.GetInt64(1);
            }
        }

        return new EventCounts(categories.Values.Sum(), categories, severities);
    }

    public async Task<long> PruneAsync(
        DateTimeOffset olderThan,
        long maxRows,
        IReadOnlyCollection<string> keepCategories,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(keepCategories);
        ArgumentOutOfRangeException.ThrowIfNegative(maxRows);

        // 类别数量由调用方固定（代码中的常量），按数量生成参数名；参数值仍然是参数（T1.18 §3）
        var parameters = new DynamicParameters();
        var keepNames = new List<string>(keepCategories.Count);
        foreach (var category in keepCategories)
        {
            var name = string.Create(CultureInfo.InvariantCulture, $"@k{keepNames.Count}");
            keepNames.Add(name);
            parameters.Add(name, category);
        }

        var notKept = keepNames.Count == 0 ? "1 = 1" : $"category NOT IN ({string.Join(", ", keepNames)})";
        parameters.Add("@OlderThan", UnixMillis.ToUnixMs(olderThan));

        await using var connection = await connectionFactory.OpenAsync(cancellationToken);
        var deleted = await DeleteInBatchesAsync(
            connection,
            $"SELECT id FROM events WHERE occurred_at < @OlderThan AND {notKept} ORDER BY id LIMIT @Batch",
            parameters,
            long.MaxValue,
            cancellationToken);

        // 行数上限只统计、只删除不在 keepCategories 中的事件：保留类别有自己的保留期，不应挤占或被挤占
        var remaining = await connection.ExecuteScalarAsync<long>(new CommandDefinition(
            $"SELECT COUNT(*) FROM events WHERE {notKept};", parameters, cancellationToken: cancellationToken));
        if (remaining > maxRows)
        {
            deleted += await DeleteInBatchesAsync(
                connection,
                $"SELECT id FROM events WHERE {notKept} ORDER BY id LIMIT @Batch",
                parameters,
                remaining - maxRows,
                cancellationToken);
        }

        return deleted;
    }

    public async Task<long> PruneCategoryAsync(string category, DateTimeOffset olderThan, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(category);

        var parameters = new DynamicParameters();
        parameters.Add("@Category", category);
        parameters.Add("@OlderThan", UnixMillis.ToUnixMs(olderThan));

        await using var connection = await connectionFactory.OpenAsync(cancellationToken);
        return await DeleteInBatchesAsync(
            connection,
            "SELECT id FROM events WHERE category = @Category AND occurred_at < @OlderThan ORDER BY id LIMIT @Batch",
            parameters,
            long.MaxValue,
            cancellationToken);
    }

    // 每批一个短事务，避免长时间阻塞写入（ADR-0009 §2.3）
    private static async Task<long> DeleteInBatchesAsync(
        DbConnection connection,
        string selectIds,
        DynamicParameters parameters,
        long limit,
        CancellationToken cancellationToken)
    {
        var sql = $"DELETE FROM events WHERE id IN ({selectIds});";
        long deleted = 0;
        while (deleted < limit)
        {
            parameters.Add("@Batch", Math.Min(PruneBatchSize, limit - deleted));
            var affected = await connection.ExecuteAsync(new CommandDefinition(sql, parameters, cancellationToken: cancellationToken));
            deleted += affected;
            if (affected == 0)
            {
                break;
            }
        }

        return deleted;
    }

    private static SecurityEvent ToEvent(EventRow row) => new()
    {
        Id = row.Id,
        OccurredAt = UnixMillis.FromUnixMs(row.OccurredAt),
        Category = row.Category,
        Kind = row.Kind,
        Severity = (EventSeverity)row.Severity,
        Feature = row.Feature is null ? null : new FeatureId(row.Feature),
        EffectiveMode = row.EffectiveMode is null ? null : Enum.Parse<FeatureMode>(row.EffectiveMode),
        Outcome = Enum.Parse<EventOutcome>(row.Outcome),
        Subject = row.Subject,
        Summary = row.Summary,
        DataJson = row.DataJson,
        CorrelationId = row.CorrelationId,
        ActorSid = row.ActorSid,
    };

    private sealed record EventRow(
        long Id,
        long OccurredAt,
        string Category,
        string Kind,
        long Severity,
        string? Feature,
        string? EffectiveMode,
        string Outcome,
        string? Subject,
        string Summary,
        string? DataJson,
        string? CorrelationId,
        string? ActorSid);
}
