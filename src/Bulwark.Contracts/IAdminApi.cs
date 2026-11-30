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
}
