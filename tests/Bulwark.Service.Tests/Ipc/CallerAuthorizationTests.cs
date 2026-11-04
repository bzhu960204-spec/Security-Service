using System.Reflection;

using Bulwark.Contracts;
using Bulwark.Ipc;
using Bulwark.Service.Ipc;

using StreamJsonRpc;

namespace Bulwark.Service.Tests.Ipc;

public sealed class CallerAuthorizationTests
{
    [Fact]
    public void AuthorizeAdmin_OrdinaryUser_ThrowsAccessDenied()
    {
        var caller = TestCallers.Create(PipeChannel.Admin);

        var ex = Assert.Throws<LocalRpcException>(() => CallerAuthorization.AuthorizeAdmin(caller));

        Assert.Equal(RpcErrorCodes.AccessDenied, ex.ErrorCode);
    }

    [Fact]
    public void AuthorizeAdmin_ElevatedAdministrator_ReturnsAdminCaller()
    {
        var caller = TestCallers.Create(PipeChannel.Admin, elevated: true);

        var admin = CallerAuthorization.AuthorizeAdmin(caller);

        Assert.Same(caller, admin.Context);
    }

    [Fact]
    public void AuthorizeAdmin_LocalSystem_ReturnsAdminCaller()
    {
        var caller = TestCallers.Create(PipeChannel.Admin, system: true);

        var admin = CallerAuthorization.AuthorizeAdmin(caller);

        Assert.Same(caller, admin.Context);
    }

    [Fact]
    public void AdminCaller_Constructor_IsNotPublic() =>
        Assert.Empty(typeof(AdminCaller).GetConstructors(BindingFlags.Public | BindingFlags.Instance));

    [Fact]
    public void AdminApiTarget_Constructor_RequiresAdminCaller()
    {
        var constructor = Assert.Single(typeof(AdminApiTarget).GetConstructors());

        Assert.Equal(typeof(AdminCaller), constructor.GetParameters()[0].ParameterType);
    }
}
