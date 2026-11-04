using Bulwark.Storage.Migrations;

namespace Bulwark.Storage.Tests.Migrations;

internal sealed class ListMigrationSource(params Migration[] migrations) : IMigrationSource
{
    public IReadOnlyList<Migration> GetMigrations() => migrations;
}
