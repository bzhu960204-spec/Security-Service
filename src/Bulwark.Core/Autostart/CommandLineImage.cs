using System.Text;

namespace Bulwark.Core.Autostart;

/// <summary>
/// 从命令行得到真正被执行的文件（ADR-0011 §3.2）。纯函数：文件是否存在由调用方判断，系统目录由调用方传入。
/// 输入应已展开环境变量。路径按 Windows 规则处理，与运行平台无关。
/// </summary>
public static class CommandLineImage
{
    private static readonly ResolvedImage Unresolved = new(null, false);

    // 宿主程序表（ADR-0011 §3.2 第 4 条）：宿主本身是微软签名的，必须看它加载 / 执行的目标
    private static readonly HostRule[] HostRules =
    [
        new("rundll32.exe", HostTarget.DllBeforeComma),
        new("regsvr32.exe", HostTarget.FirstNonSwitchArgument),
        new("mshta.exe", HostTarget.FirstNonSwitchArgument),
        new("wscript.exe", HostTarget.FirstNonSwitchArgument),
        new("cscript.exe", HostTarget.FirstNonSwitchArgument),
        new("powershell.exe", HostTarget.None),
        new("pwsh.exe", HostTarget.None),
        new("cmd.exe", HostTarget.None),
    ];

    private enum HostTarget
    {
        /// <summary>第一个参数中逗号之前的部分（DLL 路径）。</summary>
        DllBeforeComma,

        /// <summary>第一个不以 / 或 - 开头的参数。</summary>
        FirstNonSwitchArgument,

        /// <summary>没有可靠的目标。</summary>
        None,
    }

    public static ResolvedImage Resolve(string commandLine, Func<string, bool> fileExists, string systemRoot)
    {
        ArgumentNullException.ThrowIfNull(commandLine);
        ArgumentNullException.ThrowIfNull(fileExists);
        ArgumentException.ThrowIfNullOrEmpty(systemRoot);

        var locator = new Locator(fileExists, systemRoot);
        var (image, arguments) = SplitImage(commandLine.Trim(), locator);
        if (image.Length == 0)
        {
            return Unresolved;
        }

        var path = locator.Locate(image);
        var fileName = GetFileName(path ?? image);
        if (!fileName.Contains('.', StringComparison.Ordinal))
        {
            fileName += ".exe";
        }

        // 宿主即使无法定位（例如 powershell 不在 System32 根目录下）也按宿主处理：不能因为找不到宿主就漏掉脚本宿主标记
        var rule = Array.Find(HostRules, r => string.Equals(r.FileName, fileName, StringComparison.OrdinalIgnoreCase));
        if (rule is null)
        {
            return path is null ? Unresolved : new ResolvedImage(path, false);
        }

        var target = rule.Target switch
        {
            HostTarget.DllBeforeComma => DllArgument(arguments),
            HostTarget.FirstNonSwitchArgument => FirstNonSwitchArgument(arguments),
            _ => null,
        };

        // 目标无法解析（URL、参数缺失）→ 保持宿主本身并标记为脚本宿主
        if (target is null || IsUrl(target) || locator.Locate(target) is not { } targetPath)
        {
            return new ResolvedImage(path, true);
        }

        return new ResolvedImage(targetPath, false);
    }

    // 第 1、2 条：加引号取引号内；否则按空格逐段累加，第一个存在的候选；都不存在取第一个空格之前
    private static (string Image, string Arguments) SplitImage(string commandLine, Locator locator)
    {
        if (commandLine.Length == 0)
        {
            return (string.Empty, string.Empty);
        }

        if (commandLine[0] == '"')
        {
            var end = commandLine.IndexOf('"', 1);
            return end < 0
                ? (commandLine[1..].Trim(), string.Empty)
                : (commandLine[1..end].Trim(), commandLine[(end + 1)..].Trim());
        }

        for (var i = commandLine.IndexOf(' '); i >= 0; i = commandLine.IndexOf(' ', i + 1))
        {
            var candidate = commandLine[..i];
            if (locator.Find(candidate) is not null)
            {
                return (candidate, commandLine[(i + 1)..].Trim());
            }
        }

        if (locator.Find(commandLine) is not null)
        {
            return (commandLine, string.Empty);
        }

        var firstSpace = commandLine.IndexOf(' ');
        return firstSpace < 0
            ? (commandLine, string.Empty)
            : (commandLine[..firstSpace], commandLine[(firstSpace + 1)..].Trim());
    }

    private static string? DllArgument(string arguments)
    {
        if (arguments.Length == 0)
        {
            return null;
        }

        string token;
        if (arguments[0] == '"')
        {
            var end = arguments.IndexOf('"', 1);
            token = end < 0 ? arguments[1..] : arguments[1..end];
        }
        else
        {
            var end = arguments.IndexOfAny([',', ' ']);
            token = end < 0 ? arguments : arguments[..end];
        }

        token = token.Trim();
        return token.Length == 0 ? null : token;
    }

    private static string? FirstNonSwitchArgument(string arguments)
    {
        foreach (var token in Tokenize(arguments))
        {
            if (token.Length > 0 && token[0] is not ('/' or '-'))
            {
                return token;
            }
        }

        return null;
    }

    // 按空白分词；双引号内的空白不分割，引号本身去掉
    private static List<string> Tokenize(string arguments)
    {
        var tokens = new List<string>();
        var current = new StringBuilder();
        var inQuotes = false;
        var hasToken = false;
        foreach (var c in arguments)
        {
            if (c == '"')
            {
                inQuotes = !inQuotes;
                hasToken = true;
            }
            else if (char.IsWhiteSpace(c) && !inQuotes)
            {
                if (hasToken)
                {
                    tokens.Add(current.ToString());
                    current.Clear();
                    hasToken = false;
                }
            }
            else
            {
                current.Append(c);
                hasToken = true;
            }
        }

        if (hasToken)
        {
            tokens.Add(current.ToString());
        }

        return tokens;
    }

    // 有协议名（至少两个字符，排除盘符）即视为 URL：http:、https:、javascript:、vbscript: 等
    private static bool IsUrl(string value)
    {
        var colon = value.IndexOf(':');
        if (colon < 2 || !char.IsAsciiLetter(value[0]))
        {
            return false;
        }

        for (var i = 1; i < colon; i++)
        {
            if (!(char.IsAsciiLetterOrDigit(value[i]) || value[i] is '+' or '-' or '.'))
            {
                return false;
            }
        }

        return true;
    }

    private static string GetFileName(string path)
    {
        var separator = path.LastIndexOfAny(['\\', '/']);
        return separator < 0 ? path : path[(separator + 1)..];
    }

    private static bool IsFullyQualified(string path) =>
        (path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] is '\\' or '/')
        || path.StartsWith(@"\\", StringComparison.Ordinal);

    private static string Combine(string directory, string name) =>
        string.Concat(directory.TrimEnd('\\', '/'), @"\", name.TrimStart('\\', '/'));

    private sealed record HostRule(string FileName, HostTarget Target);

    private sealed class Locator(Func<string, bool> fileExists, string systemRoot)
    {
        private readonly string[] _searchDirectories = [Combine(systemRoot, "System32"), systemRoot];

        /// <summary>存在的完整路径；不存在为 null。不是完整路径时依次在 System32、SystemRoot 中查找（第 3 条）。</summary>
        public string? Find(string candidate)
        {
            if (IsFullyQualified(candidate))
            {
                return FindExact(candidate);
            }

            foreach (var directory in _searchDirectories)
            {
                if (FindExact(Combine(directory, candidate)) is { } found)
                {
                    return found;
                }
            }

            return null;
        }

        /// <summary>同 <see cref="Find"/>，但完整路径即使不存在也照样返回（由签名检查报告“文件不存在”）。</summary>
        public string? Locate(string candidate) =>
            Find(candidate) ?? (IsFullyQualified(candidate) ? candidate : null);

        private string? FindExact(string path)
        {
            if (fileExists(path))
            {
                return path;
            }

            if (!path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && fileExists(path + ".exe"))
            {
                return path + ".exe";
            }

            return null;
        }
    }
}
