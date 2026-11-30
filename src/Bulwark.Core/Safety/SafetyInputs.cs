namespace Bulwark.Core.Safety;

/// <summary>计算安全上限所需的全部原始输入（ADR-0004 §2 的来源 2–7）。</summary>
public sealed record SafetyInputs
{
    /// <summary>来源 2：受信任文件中的值；不存在或不受信任时为 null。</summary>
    public SafetyCeiling? TrustedFileCeiling { get; init; }

    /// <summary>例如“文件不存在”“不受信任：Users 有写权限”。</summary>
    public string? TrustedFileDetail { get; init; }

    /// <summary>来源 3：BULWARK_SAFETY_CEILING 的原始值。</summary>
    public string? EnvironmentCeilingRaw { get; init; }

    /// <summary>来源 4：BULWARK_HOST_PROFILE 的原始值。</summary>
    public string? HostProfileRaw { get; init; }

    /// <summary>来源 5：panic.flag 存在。</summary>
    public bool PanicFlagPresent { get; init; }

    /// <summary>来源 6：本次运行中触发过紧急开关。</summary>
    public bool RuntimePanicActive { get; init; }

    /// <summary>来源 7：数据根目录不受信任（降级模式）。</summary>
    public bool DataRootUntrusted { get; init; }
}
