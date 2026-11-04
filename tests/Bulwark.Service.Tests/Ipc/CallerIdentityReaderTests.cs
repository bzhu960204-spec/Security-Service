using System.Security.Principal;

using Bulwark.Service.Ipc;

namespace Bulwark.Service.Tests.Ipc;

public sealed class CallerIdentityReaderTests
{
    [Fact]
    public void ReadCurrentIdentity_NotImpersonating_ReturnsNull() =>
        Assert.Null(CallerIdentityReader.ReadCurrentIdentity());

    // 进程主令牌只有 Query 权限，读 IsGuest 会被拒绝，所以改在模拟令牌下读取（与真实连接中线程令牌的情形一致）
    [Fact]
    public void ReadCurrentIdentity_ImpersonatingCurrentUser_ReturnsSnapshot()
    {
        using var current = WindowsIdentity.GetCurrent();

        var snapshot = WindowsIdentity.RunImpersonated(
            current.AccessToken,
            CallerIdentityReader.ReadCurrentIdentity);

        Assert.NotNull(snapshot);
        Assert.Equal(current.User?.Value, snapshot.UserSid);
    }

    [Fact]
    public void WarmUp_ReturnsTrue() =>
        Assert.True(CallerIdentityReader.WarmUp());
}
