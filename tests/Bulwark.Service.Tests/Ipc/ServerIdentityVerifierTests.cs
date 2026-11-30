using Bulwark.Ipc;
using Bulwark.Platform.Windows.Services;
using Bulwark.Service.Hosting;

namespace Bulwark.Service.Tests.Ipc;

public sealed class ServerIdentityVerifierTests
{
    private const string Expected = @"C:\Program Files\Bulwark\Bulwark.Service.exe";

    [Fact]
    public void ServiceName_Always_MatchesTheServiceHostName() =>
        Assert.Equal(ServiceHost.ServiceName, ServerIdentityVerifier.ServiceName);

    [Fact]
    public void ServiceName_Always_MatchesTheInstalledServiceName() =>
        Assert.Equal(BulwarkServiceInfo.ServiceName, ServerIdentityVerifier.ServiceName);

    [Fact]
    public void ExpectedServiceImagePath_Always_MatchesTheInstallLocation() =>
        Assert.Equal(
            Path.Combine(BulwarkServiceInfo.InstallDirectory, BulwarkServiceInfo.ServiceExeName),
            ServerIdentityVerifier.ExpectedServiceImagePath);

    [Fact]
    public void ExpectedServiceImagePath_Always_IsUnderProgramFilesBulwark()
    {
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);

        Assert.Equal(Path.Combine(programFiles, "Bulwark", "Bulwark.Service.exe"), ServerIdentityVerifier.ExpectedServiceImagePath);
    }

    [Fact]
    public void IsServicePidMatch_ServiceNotInstalled_ReturnsFalse() =>
        Assert.False(ServerIdentityVerifier.IsServicePidMatch(null, 100));

    [Fact]
    public void IsServicePidMatch_ServiceNotRunning_ReturnsFalse() =>
        Assert.False(ServerIdentityVerifier.IsServicePidMatch(new ServiceProcessStatus(IsRunning: false, ProcessId: 100), 100));

    [Fact]
    public void IsServicePidMatch_PidMismatch_ReturnsFalse() =>
        Assert.False(ServerIdentityVerifier.IsServicePidMatch(new ServiceProcessStatus(IsRunning: true, ProcessId: 100), 101));

    [Fact]
    public void IsServicePidMatch_RunningWithoutProcessId_ReturnsFalse() =>
        Assert.False(ServerIdentityVerifier.IsServicePidMatch(new ServiceProcessStatus(IsRunning: true, ProcessId: 0), 0));

    [Fact]
    public void IsServicePidMatch_RunningAndPidMatches_ReturnsTrue() =>
        Assert.True(ServerIdentityVerifier.IsServicePidMatch(new ServiceProcessStatus(IsRunning: true, ProcessId: 100), 100));

    [Theory]
    [InlineData(@"C:\Program Files\Bulwark\Bulwark.Service.exe")]
    [InlineData(@"c:\program files\bulwark\BULWARK.SERVICE.EXE")]
    public void IsTrustedServerImage_SamePathOrDifferentCaseOnly_ReturnsTrue(string actual) =>
        Assert.True(ServerIdentityVerifier.IsTrustedServerImage(actual, Expected));

    [Theory]
    [InlineData(@"C:\Program Files\Bulwark\..\Bulwark\Bulwark.Service.exe")]
    [InlineData(@"C:\Program Files\.\Bulwark\Bulwark.Service.exe")]
    [InlineData(@"C:\Program Files\Bulwark\Bulwark.Service.exe.")]
    [InlineData(@"C:\Program Files\Bulwark\Bulwark.Service.exe. .")]
    [InlineData(@"C:\Program Files.\Bulwark\Bulwark.Service.exe")]
    [InlineData(@"C:/Program Files/Bulwark/Bulwark.Service.exe")]
    [InlineData(@"C:\Program Files\Bulwark\..\Evil\Bulwark.Service.exe")]
    [InlineData(@"C:\Program Files\Bulwark\Bulwark.Service.exe ")]
    [InlineData(@" C:\Program Files\Bulwark\Bulwark.Service.exe")]
    [InlineData(@"D:\Program Files\Bulwark\Bulwark.Service.exe")]
    [InlineData(@"C:\Program Files (x86)\Bulwark\Bulwark.Service.exe")]
    [InlineData(@"C:\Users\someone\Bulwark.Service.exe")]
    [InlineData(@"\\?\C:\Program Files\Bulwark\Bulwark.Service.exe")]
    [InlineData(@"\\server\share\Bulwark\Bulwark.Service.exe")]
    [InlineData("")]
    [InlineData("   ")]
    public void IsTrustedServerImage_DifferentOrMalformedPath_ReturnsFalse(string actual) =>
        Assert.False(ServerIdentityVerifier.IsTrustedServerImage(actual, Expected));

    [Fact]
    public async Task ProductionClient_AgainstUntrustedServer_Rejected()
    {
        // 服务端在测试进程中：BulwarkService 没有安装，管道服务端 PID 也不是 SCM 报告的进程
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        await using var server = await IpcTestServer.StartAsync(timeout.Token);
        var options = server.ClientOptions() with { Development = false };

        await Assert.ThrowsAsync<ServerIdentityException>(() => BulwarkClient.ConnectAsync(options, timeout.Token));
    }
}
