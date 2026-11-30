namespace Bulwark.Core.Safety;

/// <summary>
/// ADR-0004 §2 的计算规则（纯函数）：只有受信任文件能把上限从基线提高；
/// 其他来源只能降低，取所有来源中最严格的一个。
/// </summary>
public static class SafetyCeilingResolver
{
    private const int MaxDisplayedRawLength = 64;

    public static SafetyResolution Resolve(SafetyInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);

        var fileCeiling = inputs.TrustedFileCeiling;
        var sources = new List<CeilingSourceResult>
        {
            fileCeiling is null
                ? new(SafetySourceNames.Baseline, SafetyCeiling.ObserveOnly, "默认基线：只记录")
                : new(SafetySourceNames.Baseline, null, "已由受信任的机器配置文件取代"),
            new(SafetySourceNames.TrustedFile, fileCeiling, inputs.TrustedFileDetail ?? (fileCeiling is null ? "文件不存在" : "受信任")),
            ResolveEnvironment(inputs.EnvironmentCeilingRaw),
            ResolveHostProfile(inputs.HostProfileRaw),
            inputs.PanicFlagPresent
                ? new(SafetySourceNames.PanicFlag, SafetyCeiling.Off, "紧急开关标记存在")
                : new(SafetySourceNames.PanicFlag, null, "不存在"),
            inputs.RuntimePanicActive
                ? new(SafetySourceNames.RuntimePanic, SafetyCeiling.Off, "本次运行中已触发紧急开关")
                : new(SafetySourceNames.RuntimePanic, null, "未触发"),
            inputs.DataRootUntrusted
                ? new(SafetySourceNames.UntrustedDataRoot, SafetyCeiling.Off, "数据目录不受信任，服务处于降级模式")
                : new(SafetySourceNames.UntrustedDataRoot, null, "受信任"),
        };

        return new SafetyResolution(Compute(sources), sources);
    }

    /// <summary>
    /// 基线或受信任文件给出起点，其余来源取最小值。
    /// 只认 Baseline / TrustedFile 两个名称作为起点：任何其他来源（包括运行时追加的）都不能提高上限。
    /// </summary>
    internal static SafetyCeiling Compute(IEnumerable<CeilingSourceResult> sources)
    {
        var start = SafetyCeiling.ObserveOnly;
        var lowered = SafetyCeiling.Full;
        foreach (var source in sources)
        {
            if (source.Ceiling is not { } value)
            {
                continue;
            }

            if (source.Name == SafetySourceNames.TrustedFile)
            {
                start = value;
            }
            else if (source.Name != SafetySourceNames.Baseline && value < lowered)
            {
                lowered = value;
            }
        }

        return start < lowered ? start : lowered;
    }

    private static CeilingSourceResult ResolveEnvironment(string? raw)
    {
        var value = raw?.Trim();
        if (string.IsNullOrEmpty(value))
        {
            return new(SafetySourceNames.EnvironmentVariable, null, "未设置");
        }

        // 只接受三个名称；不用 Enum.TryParse，它会接受 "2"、"Off, Full" 这类输入
        SafetyCeiling? parsed = value.ToUpperInvariant() switch
        {
            "OFF" => SafetyCeiling.Off,
            "OBSERVEONLY" => SafetyCeiling.ObserveOnly,
            "FULL" => SafetyCeiling.Full,
            _ => null,
        };

        return parsed is { } ceiling
            ? new(SafetySourceNames.EnvironmentVariable, ceiling, $"BULWARK_SAFETY_CEILING={ceiling}（只能降低上限）")
            : new(SafetySourceNames.EnvironmentVariable, SafetyCeiling.Off, $"无效的值“{Truncate(value)}”，按完全禁用处理");
    }

    private static CeilingSourceResult ResolveHostProfile(string? raw)
    {
        var value = raw?.Trim();
        if (string.Equals(value, "company", StringComparison.OrdinalIgnoreCase))
        {
            return new(SafetySourceNames.HostProfile, SafetyCeiling.ObserveOnly, "BULWARK_HOST_PROFILE=company：公司电脑只记录");
        }

        return new(SafetySourceNames.HostProfile, null, string.IsNullOrEmpty(value) ? "未设置" : $"BULWARK_HOST_PROFILE={Truncate(value)}，不影响上限");
    }

    private static string Truncate(string value) =>
        value.Length <= MaxDisplayedRawLength ? value : value[..MaxDisplayedRawLength] + "…";
}
