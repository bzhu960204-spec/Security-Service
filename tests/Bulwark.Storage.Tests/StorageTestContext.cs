using Bulwark.Core.Hosting;
using Bulwark.Storage;
using Bulwark.Testing;

using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Time.Testing;

namespace Bulwark.Storage.Tests;

/// <summary>每个测试一个独立的临时数据库。</summary>
internal sealed class StorageTestContext : IDisposable
{
    private readonly TempDirectory temp = TempDirectory.Create();

    public StorageTestContext()
    {
        Paths = new TestAppPaths(temp.Path);
        Factory = new SqliteConnectionFactory(Paths);
    }

    public TestAppPaths Paths { get; }

    public SqliteConnectionFactory Factory { get; }

    public FakeTimeProvider Time { get; } = new(new DateTimeOffset(2026, 11, 4, 8, 0, 0, TimeSpan.Zero));

    public async Task<T?> ScalarAsync<T>(string sql, CancellationToken cancellationToken)
    {
        await using var connection = await Factory.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        var value = await command.ExecuteScalarAsync(cancellationToken);
        return value is null or DBNull ? default : (T)Convert.ChangeType(value, typeof(T), System.Globalization.CultureInfo.InvariantCulture);
    }

    public async Task ExecuteAsync(string sql, CancellationToken cancellationToken)
    {
        await using var connection = await Factory.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public void Dispose()
    {
        // 连接池会占用数据库文件，必须先释放才能删除临时目录
        SqliteConnection.ClearAllPools();
        temp.Dispose();
    }

    internal sealed class TestAppPaths(string root) : IAppPaths
    {
        public string DataRoot { get; } = root;

        public string DatabasePath { get; } = Path.Combine(root, "data", "bulwark.db");

        public string LogDirectory { get; } = Path.Combine(root, "logs");

        public string BackupDirectory { get; } = Path.Combine(root, "backup");

        public string MachineConfigDirectory { get; } = Path.Combine(root, "config");
    }
}
