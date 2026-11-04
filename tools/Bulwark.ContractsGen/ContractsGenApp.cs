using System.Text;

using Bulwark.Contracts;

namespace Bulwark.ContractsGen;

/// <summary>
/// 命令行：<c>--out &lt;路径&gt;</c> 写入生成结果；加上 <c>--check</c> 则只与现有文件比较，不一致时以退出码 1 退出。
/// </summary>
internal static class ContractsGenApp
{
    public static int Run(
        string[] args,
        TextWriter output,
        TextWriter error,
        Func<IReadOnlyCollection<Type>>? typesProvider = null)
    {
        if (!TryParse(args, out var path, out var check))
        {
            error.WriteLine("用法：Bulwark.ContractsGen --out <路径> [--check]");
            return ExitCodes.Usage;
        }

        string content;
        try
        {
            var types = typesProvider?.Invoke() ?? TypeScriptGenerator.SelectContractTypes(typeof(ServerInfo).Assembly);
            content = TypeScriptGenerator.Generate(types);
        }
        catch (UnsupportedTypeException ex)
        {
            error.WriteLine(ex.Message);
            return ExitCodes.UnsupportedType;
        }

        return check ? Check(path, content, output, error) : Write(path, content, output);
    }

    private static bool TryParse(string[] args, out string path, out bool check)
    {
        path = string.Empty;
        check = false;
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--check":
                    check = true;
                    break;
                case "--out" when i + 1 < args.Length:
                    path = args[++i];
                    break;
                default:
                    return false;
            }
        }

        return path.Length > 0;
    }

    private static int Write(string path, string content, TextWriter output)
    {
        var fullPath = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(fullPath);
        if (directory is not null)
        {
            Directory.CreateDirectory(directory);
        }

        // UTF-8 无 BOM、LF 换行，与 ui/.gitattributes 一致
        File.WriteAllText(fullPath, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        output.WriteLine($"已生成 {fullPath}");
        return ExitCodes.Success;
    }

    private static int Check(string path, string content, TextWriter output, TextWriter error)
    {
        var fullPath = Path.GetFullPath(path);
        if (!File.Exists(fullPath))
        {
            error.WriteLine($"文件不存在：{fullPath}。请运行生成器重新生成。");
            return ExitCodes.OutOfDate;
        }

        // 忽略签出时可能产生的 CRLF 差异
        var actual = File.ReadAllText(fullPath).Replace("\r\n", "\n", StringComparison.Ordinal);
        if (actual == content)
        {
            output.WriteLine("contracts.gen.ts 是最新的。");
            return ExitCodes.Success;
        }

        error.WriteLine($"{fullPath} 与 Bulwark.Contracts 不一致，请重新生成。");
        WriteDifferenceSummary(actual, content, error);
        return ExitCodes.OutOfDate;
    }

    private static void WriteDifferenceSummary(string actual, string expected, TextWriter error)
    {
        var actualLines = actual.Split('\n');
        var expectedLines = expected.Split('\n');
        var count = Math.Max(actualLines.Length, expectedLines.Length);
        for (var i = 0; i < count; i++)
        {
            var current = i < actualLines.Length ? actualLines[i] : "<无>";
            var wanted = i < expectedLines.Length ? expectedLines[i] : "<无>";
            if (current != wanted)
            {
                error.WriteLine($"第 {i + 1} 行不同：");
                error.WriteLine($"  现有：{current}");
                error.WriteLine($"  应为：{wanted}");
                return;
            }
        }
    }
}
