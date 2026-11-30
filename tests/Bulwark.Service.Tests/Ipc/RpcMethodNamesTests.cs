using Bulwark.Ipc;

namespace Bulwark.Service.Tests.Ipc;

public sealed class RpcMethodNamesTests
{
    [Theory]
    [InlineData(RpcMethodNames.UserPrefix, "GetServerInfoAsync", "user.getServerInfo")]
    [InlineData(RpcMethodNames.UserPrefix, "WhoAmIAsync", "user.whoAmI")]
    [InlineData(RpcMethodNames.AdminPrefix, "PanicAsync", "admin.panic")]
    [InlineData(RpcMethodNames.ClientPrefix, "OnServerNotificationAsync", "client.onServerNotification")]
    [InlineData(RpcMethodNames.UserPrefix, "GetSomething", "user.getSomething")]
    [InlineData(RpcMethodNames.UserPrefix, "Async", "user.async")]
    public void Transform_MethodName_ReturnsWireName(string prefix, string methodName, string expected) =>
        Assert.Equal(expected, RpcMethodNames.Transform(prefix)(methodName));

    [Fact]
    public void Transform_EmptyMethodName_Throws() =>
        Assert.Throws<ArgumentException>(() => RpcMethodNames.Transform(RpcMethodNames.UserPrefix)(string.Empty));
}
