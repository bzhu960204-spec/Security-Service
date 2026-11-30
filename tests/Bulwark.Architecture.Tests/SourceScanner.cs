using System.Text.RegularExpressions;

namespace Bulwark.Architecture.Tests;

internal static class SourceScanner
{
    /// <summary>扫描 src/ 与 tools/ 下的所有 .cs 文件（排除 obj/、bin/），返回包含任一禁用文本的行："相对路径:行号: 行内容"。</summary>
    public static IReadOnlyList<string> FindViolations(IReadOnlyCollection<string> forbiddenTokens)
    {
        var violations = new List<string>();

        foreach (var file in SourceFiles())
        {
            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                if (forbiddenTokens.Any(token => lines[i].Contains(token, StringComparison.Ordinal)))
                {
                    var relative = Path.GetRelativePath(RepositoryLayout.Root, file);
                    violations.Add($"{relative}:{i + 1}: {lines[i].Trim()}");
                }
            }
        }

        return violations;
    }

    /// <summary>与 <see cref="FindViolations"/> 相同，但按正则表达式匹配。</summary>
    public static IReadOnlyList<string> FindPatternViolations(Regex pattern)
    {
        var violations = new List<string>();

        foreach (var file in SourceFiles())
        {
            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                if (pattern.IsMatch(lines[i]))
                {
                    var relative = Path.GetRelativePath(RepositoryLayout.Root, file);
                    violations.Add($"{relative}:{i + 1}: {lines[i].Trim()}");
                }
            }
        }

        return violations;
    }

    public static IEnumerable<string> SourceFiles() =>
        RepositoryLayout.SourceFolders
            .Select(folder => Path.Combine(RepositoryLayout.Root, folder))
            .Where(Directory.Exists)
            .SelectMany(folder => Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories))
            .Where(path => !RepositoryLayout.IsBuildOutput(path));
}
