namespace Bulwark.Service.Ipc;

public static class CallerAuthorization
{
    /// <summary>不满足条件时抛出 RpcErrorCodes.AccessDenied（ADR-0006）。</summary>
    public static AdminCaller AuthorizeAdmin(CallerContext caller)
    {
        ArgumentNullException.ThrowIfNull(caller);

        if (!caller.IsElevatedAdministrator && !caller.IsLocalSystem)
        {
            throw RpcErrors.AccessDenied();
        }

        return new AdminCaller(caller);
    }
}
