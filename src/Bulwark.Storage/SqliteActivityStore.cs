using System.Text;
using System.Text.Json;

using Bulwark.Core.Activity;

using Dapper;

using Microsoft.Data.Sqlite;

namespace Bulwark.Storage;

/// <summary>行为日志的存储（ADR-0012 §3）。写入与续读位置在同一事务中更新，保证服务重启后不丢、不重（§2）。</summary>
public sealed class SqliteActivityStore(SqliteConnectionFactory connectionFactory, TimeProvider timeProvider) : IActivityStore
{
    public const string LastRecordIdKey = "activity.sysmon.last_record_id";

    private const string InsertProcessSql = """
        INSERT INTO process_activity (record_id, occurred_at, process_guid, process_id, image, command_line,
                                      current_directory, user_name, integrity_level, hashes, company, description,
                                      parent_process_guid, parent_image)
        VALUES (@RecordId, @OccurredAt, @ProcessGuid, @ProcessId, @Image, @CommandLine,
                @CurrentDirectory, @UserName, @IntegrityLevel, @Hashes, @Company, @Description,
                @ParentProcessGuid, @ParentImage);
        """;

    private const string InsertConnectionSql = """
        INSERT INTO network_activity (record_id, occurred_at, process_guid, process_id, image, user_name, protocol,
                                      initiated, source_ip, source_port, destination_ip, destination_hostname,
                                      destination_port)
        VALUES (@RecordId, @OccurredAt, @ProcessGuid, @ProcessId, @Image, @UserName, @Protocol,
                @Initiated, @SourceIp, @SourcePort, @DestinationIp, @DestinationHostname,
                @DestinationPort);
        """;

    private const string UpsertLastRecordIdSql = """
        INSERT INTO settings (key, value_json, updated_at, updated_by) VALUES (@k, @v, @t, NULL)
        ON CONFLICT(key) DO UPDATE SET value_json = excluded.value_json, updated_at = excluded.updated_at;
        """;

    // 过滤条件全部是参数；ImageContains 已转义，按字面量匹配（ADR-0005 §3）
    private const string FilterSql = """
        WHERE (@From IS NULL OR occurred_at >= @From)
          AND (@To IS NULL OR occurred_at <= @To)
          AND (@ImagePattern IS NULL OR image LIKE @ImagePattern ESCAPE '\')
          AND (@BeforeId IS NULL OR id < @BeforeId)
        ORDER BY id DESC
        LIMIT @Limit;
        """;

    private const string QueryProcessesSql = """
        SELECT id AS Id, record_id AS RecordId, occurred_at AS OccurredAt, process_guid AS ProcessGuid,
               process_id AS ProcessId, image AS Image, command_line AS CommandLine,
               current_directory AS CurrentDirectory, user_name AS UserName, integrity_level AS IntegrityLevel,
               hashes AS Hashes, company AS Company, description AS Description,
               parent_process_guid AS ParentProcessGuid, parent_image AS ParentImage
        FROM process_activity
        """ + "\n" + FilterSql;

    private const string QueryConnectionsSql = """
        SELECT id AS Id, record_id AS RecordId, occurred_at AS OccurredAt, process_guid AS ProcessGuid,
               process_id AS ProcessId, image AS Image, user_name AS UserName, protocol AS Protocol,
               initiated AS Initiated, source_ip AS SourceIp, source_port AS SourcePort,
               destination_ip AS DestinationIp, destination_hostname AS DestinationHostname,
               destination_port AS DestinationPort
        FROM network_activity
        """ + "\n" + FilterSql;

    public async Task AppendAsync(
        IReadOnlyList<ProcessActivity> processes,
        IReadOnlyList<NetworkActivity> connections,
        long lastRecordId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(processes);
        ArgumentNullException.ThrowIfNull(connections);

        await using var connection = await connectionFactory.OpenAsync(cancellationToken);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);

        if (processes.Count > 0)
        {
            await using var insert = CreateCommand(connection, transaction, InsertProcessSql,
                "@RecordId", "@OccurredAt", "@ProcessGuid", "@ProcessId", "@Image", "@CommandLine", "@CurrentDirectory",
                "@UserName", "@IntegrityLevel", "@Hashes", "@Company", "@Description", "@ParentProcessGuid", "@ParentImage");
            foreach (var p in processes)
            {
                Bind(insert,
                    p.RecordId, UnixMillis.ToUnixMs(p.OccurredAt), p.ProcessGuid, p.ProcessId, p.Image, p.CommandLine,
                    p.CurrentDirectory, p.UserName, p.IntegrityLevel, p.Hashes, p.Company, p.Description,
                    p.ParentProcessGuid, p.ParentImage);
                await insert.ExecuteNonQueryAsync(cancellationToken);
            }
        }

        if (connections.Count > 0)
        {
            await using var insert = CreateCommand(connection, transaction, InsertConnectionSql,
                "@RecordId", "@OccurredAt", "@ProcessGuid", "@ProcessId", "@Image", "@UserName", "@Protocol",
                "@Initiated", "@SourceIp", "@SourcePort", "@DestinationIp", "@DestinationHostname", "@DestinationPort");
            foreach (var c in connections)
            {
                Bind(insert,
                    c.RecordId, UnixMillis.ToUnixMs(c.OccurredAt), c.ProcessGuid, c.ProcessId, c.Image, c.UserName, c.Protocol,
                    c.Initiated ? 1 : 0, c.SourceIp, c.SourcePort, c.DestinationIp, c.DestinationHostname, c.DestinationPort);
                await insert.ExecuteNonQueryAsync(cancellationToken);
            }
        }

        await using (var upsert = CreateCommand(connection, transaction, UpsertLastRecordIdSql, "@k", "@v", "@t"))
        {
            Bind(upsert,
                LastRecordIdKey,
                JsonSerializer.Serialize(lastRecordId, BulwarkStorageJson.Options),
                UnixMillis.ToUnixMs(timeProvider.GetUtcNow()));
            await upsert.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<long?> GetLastRecordIdAsync(CancellationToken cancellationToken)
    {
        await using var connection = await connectionFactory.OpenAsync(cancellationToken);
        var json = await connection.QuerySingleOrDefaultAsync<string>(new CommandDefinition(
            "SELECT value_json FROM settings WHERE key = @Key;",
            new { Key = LastRecordIdKey },
            cancellationToken: cancellationToken));

        return json is null ? null : JsonSerializer.Deserialize<long>(json, BulwarkStorageJson.Options);
    }

    public async Task<IReadOnlyList<ProcessActivity>> QueryProcessesAsync(ActivityFilter filter, CancellationToken cancellationToken)
    {
        var parameters = ToParameters(filter);
        await using var connection = await connectionFactory.OpenAsync(cancellationToken);
        var rows = await connection.QueryAsync<ProcessRow>(new CommandDefinition(QueryProcessesSql, parameters, cancellationToken: cancellationToken));
        return rows.Select(ToProcess).ToList();
    }

    public async Task<IReadOnlyList<NetworkActivity>> QueryConnectionsAsync(ActivityFilter filter, CancellationToken cancellationToken)
    {
        var parameters = ToParameters(filter);
        await using var connection = await connectionFactory.OpenAsync(cancellationToken);
        var rows = await connection.QueryAsync<ConnectionRow>(new CommandDefinition(QueryConnectionsSql, parameters, cancellationToken: cancellationToken));
        return rows.Select(ToConnection).ToList();
    }

    /// <summary>LIKE 子串模式：%、_ 和转义字符 \ 本身按字面量匹配。</summary>
    internal static string ToContainsPattern(string value)
    {
        var builder = new StringBuilder(value.Length + 2);
        builder.Append('%');
        foreach (var ch in value)
        {
            if (ch is '%' or '_' or '\\')
            {
                builder.Append('\\');
            }

            builder.Append(ch);
        }

        return builder.Append('%').ToString();
    }

    private static object ToParameters(ActivityFilter filter)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentOutOfRangeException.ThrowIfLessThan(filter.Limit, 1, nameof(filter.Limit));

        return new
        {
            From = filter.From is { } from ? UnixMillis.ToUnixMs(from) : (long?)null,
            To = filter.To is { } to ? UnixMillis.ToUnixMs(to) : (long?)null,
            ImagePattern = string.IsNullOrEmpty(filter.ImageContains) ? null : ToContainsPattern(filter.ImageContains),
            filter.BeforeId,
            filter.Limit,
        };
    }

    // 一批记录共用一条预编译命令，每行只替换参数值
    private static SqliteCommand CreateCommand(SqliteConnection connection, SqliteTransaction transaction, string sql, params string[] names)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        foreach (var name in names)
        {
            command.Parameters.Add(new SqliteParameter { ParameterName = name });
        }

        command.Prepare();
        return command;
    }

    private static void Bind(SqliteCommand command, params object?[] values)
    {
        for (var i = 0; i < values.Length; i++)
        {
            command.Parameters[i].Value = values[i] ?? DBNull.Value;
        }
    }

    private static ProcessActivity ToProcess(ProcessRow row) => new()
    {
        Id = row.Id,
        RecordId = row.RecordId,
        OccurredAt = UnixMillis.FromUnixMs(row.OccurredAt),
        ProcessGuid = row.ProcessGuid,
        ProcessId = (int)row.ProcessId,
        Image = row.Image,
        CommandLine = row.CommandLine,
        CurrentDirectory = row.CurrentDirectory,
        UserName = row.UserName,
        IntegrityLevel = row.IntegrityLevel,
        Hashes = row.Hashes,
        Company = row.Company,
        Description = row.Description,
        ParentProcessGuid = row.ParentProcessGuid,
        ParentImage = row.ParentImage,
    };

    private static NetworkActivity ToConnection(ConnectionRow row) => new()
    {
        Id = row.Id,
        RecordId = row.RecordId,
        OccurredAt = UnixMillis.FromUnixMs(row.OccurredAt),
        ProcessGuid = row.ProcessGuid,
        ProcessId = (int)row.ProcessId,
        Image = row.Image,
        UserName = row.UserName,
        Protocol = row.Protocol,
        Initiated = row.Initiated != 0,
        SourceIp = row.SourceIp,
        SourcePort = (int)row.SourcePort,
        DestinationIp = row.DestinationIp,
        DestinationHostname = row.DestinationHostname,
        DestinationPort = (int)row.DestinationPort,
    };

    private sealed record ProcessRow(
        long Id,
        long RecordId,
        long OccurredAt,
        string ProcessGuid,
        long ProcessId,
        string Image,
        string? CommandLine,
        string? CurrentDirectory,
        string? UserName,
        string? IntegrityLevel,
        string? Hashes,
        string? Company,
        string? Description,
        string? ParentProcessGuid,
        string? ParentImage);

    private sealed record ConnectionRow(
        long Id,
        long RecordId,
        long OccurredAt,
        string ProcessGuid,
        long ProcessId,
        string Image,
        string? UserName,
        string Protocol,
        long Initiated,
        string SourceIp,
        long SourcePort,
        string DestinationIp,
        string? DestinationHostname,
        long DestinationPort);
}
