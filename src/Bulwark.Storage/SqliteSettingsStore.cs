using System.Text.Json;

using Bulwark.Core.Settings;

using Dapper;

namespace Bulwark.Storage;

public sealed class SqliteSettingsStore(SqliteConnectionFactory connectionFactory, TimeProvider timeProvider) : ISettingsStore
{
    public async Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken)
    {
        SettingKey.Validate(key);

        await using var connection = await connectionFactory.OpenAsync(cancellationToken);
        var json = await connection.QuerySingleOrDefaultAsync<string>(new CommandDefinition(
            "SELECT value_json FROM settings WHERE key = @Key;",
            new { Key = key },
            cancellationToken: cancellationToken));

        return json is null ? default : JsonSerializer.Deserialize<T>(json, BulwarkStorageJson.Options);
    }

    public async Task SetAsync<T>(string key, T value, string? updatedBy, CancellationToken cancellationToken)
    {
        SettingKey.Validate(key);
        var json = JsonSerializer.Serialize(value, BulwarkStorageJson.Options);

        await using var connection = await connectionFactory.OpenAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO settings (key, value_json, updated_at, updated_by)
            VALUES (@Key, @ValueJson, @UpdatedAt, @UpdatedBy)
            ON CONFLICT (key) DO UPDATE SET
                value_json = excluded.value_json,
                updated_at = excluded.updated_at,
                updated_by = excluded.updated_by;
            """,
            new
            {
                Key = key,
                ValueJson = json,
                UpdatedAt = UnixMillis.ToUnixMs(timeProvider.GetUtcNow()),
                UpdatedBy = updatedBy,
            },
            cancellationToken: cancellationToken));
    }

    public async Task<bool> RemoveAsync(string key, CancellationToken cancellationToken)
    {
        SettingKey.Validate(key);

        await using var connection = await connectionFactory.OpenAsync(cancellationToken);
        var affected = await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM settings WHERE key = @Key;",
            new { Key = key },
            cancellationToken: cancellationToken));
        return affected > 0;
    }
}
