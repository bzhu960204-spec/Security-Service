using System.Text.Json;

using Bulwark.Core.Safety;

namespace Bulwark.Platform.Windows.Safety;

/// <summary>
/// 读取受信任的机器配置文件 <c>safety.json</c>（ADR-0004 §2 来源 2）：
/// 不存在 → null；大于 4 KB 或未通过 <see cref="TrustedPathInspector"/> → 不受信任；内容无效 → 按不存在处理。
/// </summary>
public static class SafetyFileReader
{
    public const string FileName = "safety.json";
    public const int MaxSizeBytes = 4096;

    public static SafetyFileResult Read(string machineConfigDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(machineConfigDirectory);
        var configDirectory = Path.GetFullPath(machineConfigDirectory);
        var path = Path.Combine(configDirectory, FileName);

        if (!TrustedPathInspector.TryProbe(path, out var existing))
        {
            return new SafetyFileResult(null, "不受信任：无法读取 safety.json", IgnoredAsUntrusted: true, Invalid: false);
        }

        if (existing is null)
        {
            return new SafetyFileResult(null, "文件不存在", IgnoredAsUntrusted: false, Invalid: false);
        }

        var directories = new List<string> { configDirectory };
        if (Path.GetDirectoryName(configDirectory) is { } productDirectory)
        {
            directories.Add(productDirectory);
        }

        var trust = TrustedPathInspector.Inspect(path, directories);
        if (!trust.IsTrusted)
        {
            return new SafetyFileResult(null, trust.Reason, IgnoredAsUntrusted: true, Invalid: false);
        }

        byte[] content;
        try
        {
            if (new FileInfo(path).Length > MaxSizeBytes)
            {
                return new SafetyFileResult(null, "不受信任：文件大于 4 KB", IgnoredAsUntrusted: true, Invalid: false);
            }

            content = File.ReadAllBytes(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new SafetyFileResult(null, "无法读取文件", IgnoredAsUntrusted: false, Invalid: true);
        }

        // 读取过程中文件被替换成更大的内容同样拒绝
        if (content.Length > MaxSizeBytes)
        {
            return new SafetyFileResult(null, "不受信任：文件大于 4 KB", IgnoredAsUntrusted: true, Invalid: false);
        }

        return Parse(content);
    }

    internal static SafetyFileResult Parse(ReadOnlySpan<byte> content)
    {
        try
        {
            using var document = JsonDocument.Parse(content.ToArray());
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return Invalid("内容无效：不是 JSON 对象");
            }

            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (!string.Equals(property.Name, "safetyCeiling", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (property.Value.ValueKind != JsonValueKind.String)
                {
                    return Invalid("内容无效：safetyCeiling 必须是字符串");
                }

                SafetyCeiling? ceiling = property.Value.GetString()?.Trim().ToUpperInvariant() switch
                {
                    "OFF" => SafetyCeiling.Off,
                    "OBSERVEONLY" => SafetyCeiling.ObserveOnly,
                    "FULL" => SafetyCeiling.Full,
                    _ => null,
                };
                return ceiling is { } value
                    ? new SafetyFileResult(value, $"受信任：safetyCeiling = {value}", IgnoredAsUntrusted: false, Invalid: false)
                    : Invalid("内容无效：safetyCeiling 只能是 Off、ObserveOnly 或 Full");
            }

            return Invalid("内容无效：缺少 safetyCeiling");
        }
        catch (JsonException)
        {
            return Invalid("内容无效：不是有效的 JSON");
        }
    }

    private static SafetyFileResult Invalid(string detail) =>
        new(null, detail, IgnoredAsUntrusted: false, Invalid: true);
}
