namespace Bulwark.Storage.Migrations;

public interface IMigrationSource
{
    IReadOnlyList<Migration> GetMigrations();
}
