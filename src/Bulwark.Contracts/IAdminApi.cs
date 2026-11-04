namespace Bulwark.Contracts;

/// <summary>
/// 仅管理员管道暴露。方法由 T0.12 起添加；每个方法都必须写审计事件（ADR-0007 §6），
/// 服务端实现只能通过已授权的 AdminCaller 构造（ADR-0003 §4）。
/// </summary>
public interface IAdminApi
{
}
