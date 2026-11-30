namespace Bulwark.Service.Safety;

/// <summary>服务启动最早阶段的数据根检查结果（ADR-0005 §2）。Development 不检查，视为受信任。</summary>
/// <param name="Detail">不受信任时的原因。</param>
internal sealed record DataRootStatus(bool Degraded, string Detail)
{
    public static DataRootStatus Trusted { get; } = new(false, "受信任");
}
