using System.Xml.Linq;

namespace Bulwark.Architecture.Tests;

public sealed class ProjectReferenceRulesTests
{
    // 来源：docs/架构/ADR-0001-解决方案结构与依赖规则.md §2。修改此表必须先修改 ADR。
    private static readonly Dictionary<string, string[]> AllowedReferences = new()
    {
        ["Bulwark.Contracts"] = [],
        ["Bulwark.Core"] = [],
        ["Bulwark.Ipc"] = ["Bulwark.Contracts"],
        ["Bulwark.Platform.Windows"] = ["Bulwark.Core"],
        ["Bulwark.Storage"] = ["Bulwark.Core"],
        ["Bulwark.Service"] = ["Bulwark.Core", "Bulwark.Contracts", "Bulwark.Ipc", "Bulwark.Platform.Windows", "Bulwark.Storage"],
        ["Bulwark.Desktop"] = ["Bulwark.Contracts", "Bulwark.Ipc"],
        ["Bulwark.Cli"] = ["Bulwark.Core", "Bulwark.Contracts", "Bulwark.Ipc", "Bulwark.Platform.Windows"],
        ["Bulwark.ContractsGen"] = ["Bulwark.Contracts"],
    };

    [Fact]
    public void ProjectReferences_Always_FollowAdr0001()
    {
        var violations = new List<string>();

        foreach (var projectFile in RepositoryLayout.ProjectFiles())
        {
            var project = Path.GetFileNameWithoutExtension(projectFile);
            if (!AllowedReferences.TryGetValue(project, out var allowed))
            {
                violations.Add($"{project}: not listed in ADR-0001 §2 (add it to the ADR and to this test first)");
                continue;
            }

            foreach (var reference in ReadProjectReferences(projectFile).Where(r => !allowed.Contains(r)))
            {
                violations.Add($"{project} -> {reference}: not allowed by ADR-0001 §2");
            }
        }

        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
    }

    [Fact]
    public void ProjectFiles_Always_AreDiscovered()
    {
        var found = RepositoryLayout.ProjectFiles().Select(Path.GetFileNameWithoutExtension).ToArray();

        Assert.NotEmpty(found);
        Assert.Contains("Bulwark.Desktop", found);
    }

    private static IEnumerable<string> ReadProjectReferences(string projectFile) =>
        XDocument.Load(projectFile)
            .Descendants("ProjectReference")
            .Select(e => (string?)e.Attribute("Include"))
            .OfType<string>()
            .Select(include => Path.GetFileNameWithoutExtension(include.Replace('\\', Path.DirectorySeparatorChar)));
}
