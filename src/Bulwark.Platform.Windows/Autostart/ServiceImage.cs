using Bulwark.Core.Autostart;

namespace Bulwark.Platform.Windows.Autostart;

/// <summary>服务 / 驱动的 ImagePath 解析（ADR-0011 §2.1 细节）。</summary>
/// <param name="Image">解析结果；无法解析为 null。</param>
/// <param name="HostedBySvchost">共享服务（svchost.exe -k 组），Image 取 ServiceDll。</param>
internal sealed record ServiceImage(ResolvedImage? Image, bool HostedBySvchost)
{
    /// <summary>
    /// rawImagePath / rawServiceDll 为注册表原值（未展开）。驱动没有 ImagePath 时按 Windows 的默认位置
    /// System32\drivers\&lt;服务名&gt;.sys；svchost 服务取 ServiceDll（没有 ServiceDll → 无法解析）。
    /// </summary>
    public static ServiceImage Resolve(
        string? rawImagePath,
        string? rawServiceDll,
        bool isDriver,
        string serviceName,
        UserEnvironmentExpander expander,
        Func<string, bool> fileExists,
        string systemRoot)
    {
        if (string.IsNullOrWhiteSpace(rawImagePath))
        {
            return isDriver
                ? new ServiceImage(new ResolvedImage($@"{systemRoot.TrimEnd('\\')}\System32\drivers\{serviceName}.sys", false), false)
                : new ServiceImage(null, false);
        }

        var image = CommandLineImage.Resolve(NormalizeNtPath(expander.Expand(rawImagePath), systemRoot), fileExists, systemRoot);
        if (!string.Equals(Path.GetFileName(image.Path), "svchost.exe", StringComparison.OrdinalIgnoreCase))
        {
            return new ServiceImage(image, false);
        }

        if (string.IsNullOrWhiteSpace(rawServiceDll))
        {
            return new ServiceImage(null, true);
        }

        var dll = NormalizeNtPath(expander.Expand(rawServiceDll), systemRoot).Trim('"');
        return new ServiceImage(CommandLineImage.Resolve($"\"{dll}\"", fileExists, systemRoot), true);
    }

    /// <summary>服务与驱动常用的内核路径写法：\SystemRoot\…、\??\C:\…、System32\…（相对 SystemRoot）。</summary>
    internal static string NormalizeNtPath(string path, string systemRoot)
    {
        var trimmed = path.Trim();
        var root = systemRoot.TrimEnd('\\');
        if (trimmed.StartsWith(@"\SystemRoot\", StringComparison.OrdinalIgnoreCase))
        {
            return root + trimmed[@"\SystemRoot".Length..];
        }

        if (trimmed.StartsWith(@"\??\", StringComparison.Ordinal) || trimmed.StartsWith(@"\\?\", StringComparison.Ordinal))
        {
            return trimmed[4..];
        }

        if (trimmed.StartsWith(@"System32\", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith(@"SysWOW64\", StringComparison.OrdinalIgnoreCase))
        {
            return $@"{root}\{trimmed}";
        }

        return trimmed;
    }
}
