using Bulwark.Core.Events;
using Bulwark.Core.Safety;

using Dapper;

namespace Bulwark.Storage;

public sealed class SqliteEventStore(SqliteConnectionFactory connectionFactory) : IEventStore
{
    private const int MaxLimit = 1000;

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
