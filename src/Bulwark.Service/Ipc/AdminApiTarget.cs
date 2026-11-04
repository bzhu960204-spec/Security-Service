using Bulwark.Contracts;

namespace Bulwark.Service.Ipc;

/// <summary>管理员接口的实现；只能通过已授权的 <see cref="AdminCaller"/> 构造（ADR-0003 §4）。</summary>
internal sealed class AdminApiTarget(AdminCaller caller) : IAdminApi
{
    public AdminCaller Caller { get; } = caller;
}
