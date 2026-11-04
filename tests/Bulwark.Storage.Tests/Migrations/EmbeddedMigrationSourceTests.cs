using Bulwark.Storage.Migrations;

namespace Bulwark.Storage.Tests.Migrations;

public sealed class EmbeddedMigrationSourceTests
{
    [Fact]
    public void GetMigrations_Always_ReturnsInitMigrationWithScript()
    {
        var migrations = new EmbeddedMigrationSource().GetMigrations();

        var init = Assert.Single(migrations);
        Assert.Equal(1, init.Version);
        Assert.Equal("init", init.Name);
        Assert.Contains("CREATE TABLE events", init.Sql, StringComparison.Ordinal);
        Assert.DoesNotContain("journal_mode", init.Sql, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("1_init.sql")]
    [InlineData("0001_Init.sql")]
    [InlineData("0001-init.sql")]
    [InlineData("0001_init.txt")]
    [InlineData("0001_.sql")]
    public void Build_InvalidFileName_Throws(string fileName)
    {
        Assert.Throws<MigrationException>(() => EmbeddedMigrationSource.Build([(fileName, "SELECT 1;")]));
    }

    [Fact]
    public void Build_DuplicateVersion_Throws()
    {
        var ex = Assert.Throws<MigrationException>(() => EmbeddedMigrationSource.Build(
            [("0001_a.sql", "SELECT 1;"), ("0001_b.sql", "SELECT 2;")]));

        Assert.Contains("Duplicate", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_VersionGap_Throws()
    {
        var ex = Assert.Throws<MigrationException>(() => EmbeddedMigrationSource.Build(
            [("0001_a.sql", "SELECT 1;"), ("0003_c.sql", "SELECT 3;")]));

        Assert.Contains("consecutive", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_NotStartingAtOne_Throws()
    {
        Assert.Throws<MigrationException>(() => EmbeddedMigrationSource.Build([("0002_a.sql", "SELECT 1;")]));
    }

    [Fact]
    public void Build_ValidScriptsInAnyOrder_ReturnsAscendingVersions()
    {
        var migrations = EmbeddedMigrationSource.Build(
            [("0002_b.sql", "SELECT 2;"), ("0001_a.sql", "SELECT 1;")]);

        Assert.Equal([1, 2], migrations.Select(m => m.Version));
        Assert.Equal(["a", "b"], migrations.Select(m => m.Name));
    }
}
