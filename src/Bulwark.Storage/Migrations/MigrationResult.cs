namespace Bulwark.Storage.Migrations;

/// <param name="FromVersion">运行前数据库的版本（空库为 0）。</param>
/// <param name="ToVersion">运行后数据库的版本。</param>
/// <param name="Applied">本次执行的迁移版本号。</param>
/// <param name="BackupPath">迁移前的备份文件；没有备份时为 null。</param>
public sealed record MigrationResult(int FromVersion, int ToVersion, IReadOnlyList<int> Applied, string? BackupPath);
