using System.Text;

namespace Bulwark.Platform.Windows.Autostart;

/// <summary>
/// 展开命令行中的环境变量（ADR-0011 §3.1）。User 范围先用该用户的配置文件路径替换
/// %USERPROFILE%、%APPDATA%、%LOCALAPPDATA%，再展开其余系统变量；Machine 范围（没有配置文件路径）只用系统变量。
/// 未知的变量原样保留（与 ExpandEnvironmentVariables 一致）。
/// </summary>
internal sealed class UserEnvironmentExpander
{
    private readonly Dictionary<string, string> _variables;

    public UserEnvironmentExpander(string? profilePath, IReadOnlyDictionary<string, string> systemEnvironment)
    {
        ArgumentNullException.ThrowIfNull(systemEnvironment);
        _variables = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in systemEnvironment)
        {
            _variables[name] = value;
        }

        if (!string.IsNullOrEmpty(profilePath))
        {
            var profile = profilePath.TrimEnd('\\');
            _variables["USERPROFILE"] = profile;
            _variables["APPDATA"] = profile + @"\AppData\Roaming";
            _variables["LOCALAPPDATA"] = profile + @"\AppData\Local";
        }
    }

    public string Expand(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (!value.Contains('%', StringComparison.Ordinal))
        {
            return value;
        }

        var builder = new StringBuilder(value.Length);
        var position = 0;
        while (position < value.Length)
        {
            var start = value.IndexOf('%', position);
            var end = start < 0 ? -1 : value.IndexOf('%', start + 1);
            if (end < 0)
            {
                builder.Append(value, position, value.Length - position);
                break;
            }

            var name = value[(start + 1)..end];
            if (name.Length > 0 && _variables.TryGetValue(name, out var replacement))
            {
                builder.Append(value, position, start - position).Append(replacement);
                position = end + 1;
            }
            else
            {
                // 不是变量：保留第一个 %，第二个 % 可能是下一个变量的开头
                builder.Append(value, position, end - position);
                position = end;
            }
        }

        return builder.ToString();
    }
}
