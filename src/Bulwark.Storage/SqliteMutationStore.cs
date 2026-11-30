using Bulwark.Core.Safety;

using Dapper;

namespace Bulwark.Storage;

/// <summary>mutations 表（ADR-0005 §6）。所有 SQL 都是固定文本 + 参数。</summary>
public sealed class SqliteMutationStore(SqliteConnectionFactory connectionFactory) : IMutationStore
{
    private const int MaxQueryLimit = 1000;

    private const string SelectColumns = """
        SELECT id AS Id, feature AS Feature, kind AS Kind, subject AS Subject, description AS Description,
               undo_type AS UndoType, undo_payload_json AS UndoPayloadJson, status AS Status, error AS Error,
               trigger AS Trigger, correlation_id AS CorrelationId, actor_sid AS ActorSid,
               created_at AS CreatedAt, applied_at AS AppliedAt, reverted_at AS RevertedAt
        FROM mutations
        """;

    public async Task<long> InsertPendingAsync(MutationRecord record, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(record);
        if (record.Status != MutationStatus.Pending)
        {
            throw new ArgumentException("New mutation records must be Pending.", nameof(record));
        }

        const string sql = """
            INSERT INTO mutations (feature, kind, subject, description, undo_type, undo_payload_json, status, error,
                                   trigger, correlation_id, actor_sid, created_at, applied_at, reverted_at)
            VALUES (@Feature, @Kind, @Subject, @Description, @UndoType, @UndoPayloadJson, @Status, NULL,
                    @Trigger, @CorrelationId, @ActorSid, @CreatedAt, NULL, NULL);
            SELECT last_insert_rowid();
            """;
        var parameters = new
        {
            Feature = record.Feature.Value,
            Kind = record.Kind.ToString(),
            record.Subject,
            record.Description,
            UndoType = record.Undo?.UndoType,
            UndoPayloadJson = record.Undo?.PayloadJson,
            Status = MutationStatus.Pending.ToString(),
            record.Trigger,
            record.CorrelationId,
            record.ActorSid,
            CreatedAt = UnixMillis.ToUnixMs(record.CreatedAt),
        };

        await using var connection = await connectionFactory.OpenAsync(cancellationToken);
        return await connection.ExecuteScalarAsync<long>(new CommandDefinition(sql, parameters, cancellationToken: cancellationToken));
    }

    public Task MarkAppliedAsync(long id, DateTimeOffset appliedAt, CancellationToken cancellationToken) =>
        UpdateAsync(
            "UPDATE mutations SET status = @Status, applied_at = @At WHERE id = @Id;",
            new { Id = id, Status = MutationStatus.Applied.ToString(), At = UnixMillis.ToUnixMs(appliedAt) },
            cancellationToken);

    public Task MarkFailedAsync(long id, string errorMessage, CancellationToken cancellationToken) =>
        UpdateAsync(
            "UPDATE mutations SET status = @Status, error = @Error WHERE id = @Id;",
            new { Id = id, Status = MutationStatus.Failed.ToString(), Error = errorMessage },
            cancellationToken);

    public Task MarkUnknownAsync(long id, CancellationToken cancellationToken) =>
        UpdateAsync(
            "UPDATE mutations SET status = @Status WHERE id = @Id;",
            new { Id = id, Status = MutationStatus.Unknown.ToString() },
            cancellationToken);

    public Task MarkRevertedAsync(long id, DateTimeOffset revertedAt, CancellationToken cancellationToken) =>
        UpdateAsync(
            "UPDATE mutations SET status = @Status, reverted_at = @At WHERE id = @Id;",
            new { Id = id, Status = MutationStatus.Reverted.ToString(), At = UnixMillis.ToUnixMs(revertedAt) },
            cancellationToken);

    public Task MarkRevertFailedAsync(long id, string errorMessage, CancellationToken cancellationToken) =>
        UpdateAsync(
            "UPDATE mutations SET status = @Status, error = @Error WHERE id = @Id;",
            new { Id = id, Status = MutationStatus.RevertFailed.ToString(), Error = errorMessage },
            cancellationToken);

    public async Task<MutationRecord?> GetAsync(long id, CancellationToken cancellationToken)
    {
        await using var connection = await connectionFactory.OpenAsync(cancellationToken);
        var row = await connection.QuerySingleOrDefaultAsync<MutationRow>(
            new CommandDefinition(SelectColumns + " WHERE id = @Id;", new { Id = id }, cancellationToken: cancellationToken));
        return row is null ? null : ToRecord(row);
    }

    public async Task<IReadOnlyList<MutationRecord>> GetRevertibleAsync(CancellationToken cancellationToken)
    {
        await using var connection = await connectionFactory.OpenAsync(cancellationToken);
        var rows = await connection.QueryAsync<MutationRow>(new CommandDefinition(
            SelectColumns + " WHERE status IN (@Applied, @Unknown) AND undo_type IS NOT NULL ORDER BY id DESC;",
            new { Applied = MutationStatus.Applied.ToString(), Unknown = MutationStatus.Unknown.ToString() },
            cancellationToken: cancellationToken));
        return rows.Select(ToRecord).ToList();
    }

    public async Task<int> MarkPendingAsUnknownAsync(CancellationToken cancellationToken)
    {
        await using var connection = await connectionFactory.OpenAsync(cancellationToken);
        return await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE mutations SET status = @Unknown WHERE status = @Pending;",
            new { Unknown = MutationStatus.Unknown.ToString(), Pending = MutationStatus.Pending.ToString() },
            cancellationToken: cancellationToken));
    }

    public async Task<IReadOnlyList<MutationRecord>> QueryAsync(long? beforeId, int limit, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);

        await using var connection = await connectionFactory.OpenAsync(cancellationToken);
        var rows = await connection.QueryAsync<MutationRow>(new CommandDefinition(
            SelectColumns + " WHERE (@BeforeId IS NULL OR id < @BeforeId) ORDER BY id DESC LIMIT @Limit;",
            new { BeforeId = beforeId, Limit = Math.Min(limit, MaxQueryLimit) },
            cancellationToken: cancellationToken));
        return rows.Select(ToRecord).ToList();
    }

    private async Task UpdateAsync(string sql, object parameters, CancellationToken cancellationToken)
    {
        await using var connection = await connectionFactory.OpenAsync(cancellationToken);
        var affected = await connection.ExecuteAsync(new CommandDefinition(sql, parameters, cancellationToken: cancellationToken));
        if (affected != 1)
        {
            throw new InvalidOperationException("Mutation record not found.");
        }
    }

    private static MutationRecord ToRecord(MutationRow row) => new()
    {
        Id = row.Id,
        Feature = new FeatureId(row.Feature),
        Kind = Enum.Parse<MutationKind>(row.Kind),
        Subject = row.Subject,
        Description = row.Description,
        Undo = row.UndoType is null ? null : new UndoRecord(row.UndoType, row.UndoPayloadJson ?? string.Empty),
        Status = Enum.Parse<MutationStatus>(row.Status),
        Error = row.Error,
        Trigger = row.Trigger,
        CorrelationId = row.CorrelationId,
        ActorSid = row.ActorSid,
        CreatedAt = UnixMillis.FromUnixMs(row.CreatedAt),
        AppliedAt = row.AppliedAt is { } applied ? UnixMillis.FromUnixMs(applied) : null,
        RevertedAt = row.RevertedAt is { } reverted ? UnixMillis.FromUnixMs(reverted) : null,
    };

    private sealed record MutationRow(
        long Id,
        string Feature,
        string Kind,
        string Subject,
        string Description,
        string? UndoType,
        string? UndoPayloadJson,
        string Status,
        string? Error,
        string Trigger,
        string? CorrelationId,
        string? ActorSid,
        long CreatedAt,
        long? AppliedAt,
        long? RevertedAt);
}
