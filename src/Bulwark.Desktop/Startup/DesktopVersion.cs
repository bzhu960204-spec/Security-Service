using System.Reflection;

namespace Bulwark.Desktop.Startup;

internal static class DesktopVersion
{
    public static string Current { get; } = Normalize(
        typeof(DesktopVersion).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);

    /// <summary>去掉 SourceLink 附加的 "+commit"。</summary>
    internal static string Normalize(string? informationalVersion)
    {
        if (string.IsNullOrWhiteSpace(informationalVersion))
        {
            return "0.0.0";
        }

        var plus = informationalVersion.IndexOf('+', StringComparison.Ordinal);
        return plus < 0 ? informationalVersion : informationalVersion[..plus];
    }
}
