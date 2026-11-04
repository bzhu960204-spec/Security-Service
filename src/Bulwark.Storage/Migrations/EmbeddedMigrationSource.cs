using System.Reflection;
using System.Text.RegularExpressions;

namespace Bulwark.Storage.Migrations;

/// <summary>从嵌入资源 <c>Migrations/NNNN_name.sql</c> 读取迁移脚本。</summary>
public sealed partial class EmbeddedMigrationSource : IMigrationSource
{
    private const string ResourcePrefix = "Migrations/";

    private readonly Assembly assembly;

    public EmbeddedMigrationSource()
        : this(typeof(EmbeddedMigrationSource).Assembly)
    {
    }

    public EmbeddedMigrationSource(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        this.assembly = assembly;
    }

    public IReadOnlyList<Migration> GetMigrations()
    {
        var scripts = new List<(string FileName, string Sql)>();
        foreach (var resourceName in assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith(ResourcePrefix, StringComparison.Ordinal)))
        {
            using var stream = assembly.GetManifestResourceStream(resourceName)
                ?? throw new MigrationException($"Embedded resource '{resourceName}' could not be opened.");
            using var reader = new StreamReader(stream);
            scripts.Add((resourceName[ResourcePrefix.Length..], reader.ReadToEnd()));
        }

        return Build(scripts);
    }

    /// <summary>校验文件名格式、编号唯一且从 1 开始连续，按版本升序返回。</summary>
    internal static IReadOnlyList<Migration> Build(IEnumerable<(string FileName, string Sql)> scripts)
    {
        var migrations = new List<Migration>();
        foreach (var (fileName, sql) in scripts)
        {
            var match = FileNamePattern().Match(fileName);
            if (!match.Success)
            {
                throw new MigrationException($"Migration file name '{fileName}' does not match NNNN_name.sql.");
            }

            migrations.Add(new Migration(
                int.Parse(match.Groups["version"].Value, System.Globalization.CultureInfo.InvariantCulture),
                match.Groups["name"].Value,
                sql));
        }

        migrations.Sort((a, b) => a.Version.CompareTo(b.Version));
        for (var i = 0; i < migrations.Count; i++)
        {
            var migration = migrations[i];
            if (i > 0 && migration.Version == migrations[i - 1].Version)
            {
                throw new MigrationException($"Duplicate migration version {migration.Version}.");
            }

            if (migration.Version != i + 1)
            {
                throw new MigrationException(
                    $"Migration versions must be consecutive starting at 1; expected {i + 1} but found {migration.Version}.");
            }
        }

        return migrations;
    }

    [GeneratedRegex(@"^(?<version>\d{4})_(?<name>[a-z0-9_]+)\.sql\z", RegexOptions.CultureInvariant)]
    private static partial Regex FileNamePattern();
}
