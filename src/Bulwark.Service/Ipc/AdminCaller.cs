namespace Bulwark.Service.Ipc;

/// <summary>只能由 <see cref="CallerAuthorization.AuthorizeAdmin"/> 创建，代表“已验证为已提权管理员或 SYSTEM 的调用方”（ADR-0003 §4）。</summary>
public sealed class AdminCaller
{
    internal AdminCaller(CallerContext context)
    {
        Context = context;
    }

    public CallerContext Context { get; }
}
