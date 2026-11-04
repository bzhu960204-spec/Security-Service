using System.Reflection;

namespace Bulwark.Core;

public static class ProductInfo
{
    public const string Name = "Bulwark";
    public const string DisplayName = "壁垒";

    /// <summary>来自程序集的 AssemblyInformationalVersion，去掉 "+&lt;commit&gt;" 后缀。</summary>
    public static string Version { get; } = ReadVersion();

    private static string ReadVersion()
    {
        var assembly = typeof(ProductInfo).Assembly;
        var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (string.IsNullOrWhiteSpace(informational))
        {
            return assembly.GetName().Version?.ToString(3) ?? "0.0.0";
        }

        var plus = informational.IndexOf('+', StringComparison.Ordinal);
        return plus >= 0 ? informational[..plus] : informational;
    }
}
