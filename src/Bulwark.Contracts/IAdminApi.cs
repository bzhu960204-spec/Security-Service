namespace Bulwark.Contracts;

/// <summary>
/// 仅管理员管道暴露。每个方法都必须写审计事件（ADR-0007 §6），
/// 服务端实现只能通过已授权的 AdminCaller 构造（ADR-0003 §4）。
/// </summary>
public interface IAdminApi
{
    /// <summary>
    /// 紧急开关（ADR-0004 §4）：返回前上限已降为 Off；随后等待后台撤销完成并返回汇总。
    /// 调用方取消只是不再等待，撤销照常继续。
    /// </summary>
    Task<PanicResult> PanicAsync(PanicRequest request, CancellationToken cancellationToken);

    /// <summary>修改功能的配置模式（ADR-0009 §1.3）。不会提高安全上限：有效模式仍受上限夹取。</summary>
    Task SetFeatureModeAsync(SetFeatureModeRequest request, CancellationToken cancellationToken);

    /// <summary>清零连续失败计数并重新评估功能；有效模式为 Disabled → FeatureDisabled。</summary>
    Task RestartFeatureAsync(FeatureRequest request, CancellationToken cancellationToken);

    /// <summary>经改动闸门撤销一条改动记录（ADR-0004 §4）。</summary>
    Task<MutationResult> RevertMutationAsync(RevertMutationRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// 自定义路径扫描（ADR-0009 §5.2、§6）：服务端以自己的视角校验路径（本机磁盘上的普通目录），经改动闸门，立即返回。
    /// 扫描进行中 → Conflict。
    /// </summary>
    Task<MutationResult> StartDefenderCustomScanAsync(CustomScanRequest request, CancellationToken cancellationToken);

    /// <summary>完整的 Defender 威胁记录（含受影响的资源），按检测时间倒序，最多 200 条（ADR-0009 §6）。写审计事件。</summary>
    Task<IReadOnlyList<DefenderThreatDetailInfo>> GetDefenderThreatDetailsAsync(CancellationToken cancellationToken);
}
