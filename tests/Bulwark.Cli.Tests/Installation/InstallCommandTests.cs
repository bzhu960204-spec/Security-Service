using Bulwark.Platform.Windows.Security;
using Bulwark.Platform.Windows.Services;

using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Bulwark.Cli.Tests.Installation;

public sealed class InstallCommandTests
{
    private const string ServiceName = BulwarkServiceInfo.ServiceName;
    private const string Source = BulwarkServiceInfo.EventLogSource;

    [Fact]
    public async Task Install_NotElevated_ReturnsAccessDeniedWithoutChanges()
    {
        using var fixture = new InstallerFixture(elevated: false);

        var exitCode = await fixture.InstallAsync();

        Assert.Equal(ExitCodes.AccessDenied, exitCode);
        Assert.Contains("请以管理员身份运行", fixture.Error.ToString(), StringComparison.Ordinal);
        fixture.AssertNoMutations();
    }

    [Fact]
    public async Task Install_AllStepsSucceed_RunsStepsInOrderAndReturnsSuccess()
    {
        using var fixture = new InstallerFixture();

        var exitCode = await fixture.InstallAsync();

        Assert.Equal(ExitCodes.Success, exitCode);
        Received.InOrder(() =>
        {
            fixture.Files.DeployAsync(fixture.PublishDirectory, InstallerFixture.InstallDirectory, Arg.Any<CancellationToken>());
            fixture.DataRoot.ProvisionAsync(InstallerFixture.DataRootPath, Arg.Any<CancellationToken>());
            fixture.EventLogSources.CreateSourceAsync(Source, "Application", Arg.Any<CancellationToken>());
            fixture.Services.CreateAsync(
                Arg.Is<ServiceCreationSpec>(s => s.ServiceName == ServiceName
                    && s.ExecutablePath == Path.Combine(InstallerFixture.InstallDirectory, BulwarkServiceInfo.ServiceExeName)),
                Arg.Any<CancellationToken>());
            fixture.Services.StartAsync(ServiceName, TimeSpan.FromSeconds(30), Arg.Any<CancellationToken>());
            fixture.ServerInfo.GetServerInfoAsync(false, Arg.Any<CancellationToken>());
        });
        await fixture.Files.DidNotReceive().DeleteDirectoryAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
        await fixture.Services.DidNotReceive().DeleteAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
        Assert.Contains("安装完成", fixture.Output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Install_ServiceAlreadyExists_ReturnsErrorWithoutCopyingFiles()
    {
        using var fixture = new InstallerFixture();
        fixture.Services.QueryAsync(ServiceName, Arg.Any<CancellationToken>())
            .Returns(new ServiceDetails("Running", "Automatic", null));

        var exitCode = await fixture.InstallAsync();

        Assert.Equal(ExitCodes.GeneralError, exitCode);
        Assert.Contains("请先卸载", fixture.Error.ToString(), StringComparison.Ordinal);
        fixture.AssertNoMutations();
    }

    [Fact]
    public async Task Install_MissingExecutable_ReturnsUsageErrorWithoutChanges()
    {
        using var fixture = new InstallerFixture();
        File.Delete(Path.Combine(fixture.PublishDirectory, BulwarkServiceInfo.DesktopExeName));

        var exitCode = await fixture.InstallAsync();

        Assert.Equal(ExitCodes.UsageError, exitCode);
        fixture.AssertNoMutations();
    }

    [Fact]
    public async Task Install_ProvisionDataRootFails_RemovesCopiedFilesOnly()
    {
        using var fixture = new InstallerFixture();
        fixture.DataRoot.ProvisionAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).ThrowsAsync(new IOException("boom"));

        var exitCode = await fixture.InstallAsync();

        Assert.Equal(ExitCodes.GeneralError, exitCode);
        await fixture.Files.Received(1).DeleteDirectoryAsync(InstallerFixture.InstallDirectory, Arg.Any<CancellationToken>());
        await fixture.Files.DidNotReceive().DeleteDirectoryAsync(InstallerFixture.DataRootPath, Arg.Any<CancellationToken>());
        await fixture.EventLogSources.DidNotReceive().CreateSourceAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        await fixture.Services.DidNotReceive().CreateAsync(Arg.Any<ServiceCreationSpec>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Install_DataRootUntrusted_ExplainsAndRemovesCopiedFilesOnly()
    {
        // T0.11 R2：安装程序拒绝接管抢先创建的数据目录，并告诉管理员怎么处理
        using var fixture = new InstallerFixture();
        fixture.DataRoot.ProvisionAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new UntrustedDataRootException("untrusted"));

        var exitCode = await fixture.InstallAsync();

        Assert.Equal(ExitCodes.GeneralError, exitCode);
        Assert.Contains("拒绝接管", fixture.Error.ToString(), StringComparison.Ordinal);
        Assert.Contains(InstallerFixture.DataRootPath, fixture.Error.ToString(), StringComparison.Ordinal);
        await fixture.Files.Received(1).DeleteDirectoryAsync(InstallerFixture.InstallDirectory, Arg.Any<CancellationToken>());
        await fixture.Files.DidNotReceive().DeleteDirectoryAsync(InstallerFixture.DataRootPath, Arg.Any<CancellationToken>());
        await fixture.Services.DidNotReceive().CreateAsync(Arg.Any<ServiceCreationSpec>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Install_CreateServiceFails_RollsBackCompletedStepsInReverseOrder()
    {
        using var fixture = new InstallerFixture();
        fixture.Services.CreateAsync(Arg.Any<ServiceCreationSpec>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("boom"));

        var exitCode = await fixture.InstallAsync();

        Assert.Equal(ExitCodes.GeneralError, exitCode);
        Received.InOrder(() =>
        {
            fixture.EventLogSources.DeleteSourceAsync(Source, Arg.Any<CancellationToken>());
            fixture.Files.DeleteDirectoryAsync(InstallerFixture.DataRootPath, Arg.Any<CancellationToken>());
            fixture.Files.DeleteDirectoryAsync(InstallerFixture.InstallDirectory, Arg.Any<CancellationToken>());
        });
        await fixture.Services.DidNotReceive().DeleteAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
        await fixture.Services.DidNotReceive().StartAsync(Arg.Any<string>(), Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Install_StartServiceFails_RollsBackAllStepsInReverseOrder()
    {
        using var fixture = new InstallerFixture();
        fixture.Services.StartAsync(ServiceName, Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new TimeoutException("boom"));

        var exitCode = await fixture.InstallAsync();

        Assert.Equal(ExitCodes.GeneralError, exitCode);
        Received.InOrder(() =>
        {
            fixture.Services.StopAsync(ServiceName, Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>());
            fixture.Services.DeleteAsync(ServiceName, Arg.Any<CancellationToken>());
            fixture.EventLogSources.DeleteSourceAsync(Source, Arg.Any<CancellationToken>());
            fixture.Files.DeleteDirectoryAsync(InstallerFixture.DataRootPath, Arg.Any<CancellationToken>());
            fixture.Files.DeleteDirectoryAsync(InstallerFixture.InstallDirectory, Arg.Any<CancellationToken>());
        });
        await fixture.ServerInfo.DidNotReceive().GetServerInfoAsync(Arg.Any<bool>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Install_PreexistingEventSourceAndDataRoot_AreNotRemovedOnRollback()
    {
        using var fixture = new InstallerFixture();
        fixture.EventLogSources.SourceExistsAsync(Source, Arg.Any<CancellationToken>()).Returns(true);
        fixture.DataRoot.ProvisionAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(false);
        fixture.Services.StartAsync(ServiceName, Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new TimeoutException("boom"));

        var exitCode = await fixture.InstallAsync();

        Assert.Equal(ExitCodes.GeneralError, exitCode);
        await fixture.EventLogSources.DidNotReceive().CreateSourceAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        await fixture.EventLogSources.DidNotReceive().DeleteSourceAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
        await fixture.Files.DidNotReceive().DeleteDirectoryAsync(InstallerFixture.DataRootPath, Arg.Any<CancellationToken>());
        await fixture.Services.Received(1).DeleteAsync(ServiceName, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Install_RollbackStepFails_ContinuesWithRemainingSteps()
    {
        using var fixture = new InstallerFixture();
        fixture.Services.StartAsync(ServiceName, Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new TimeoutException("boom"));
        fixture.Services.DeleteAsync(ServiceName, Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("boom"));

        var exitCode = await fixture.InstallAsync();

        Assert.Equal(ExitCodes.GeneralError, exitCode);
        await fixture.Files.Received(1).DeleteDirectoryAsync(InstallerFixture.InstallDirectory, Arg.Any<CancellationToken>());
        Assert.Contains("部分步骤未能撤销", fixture.Error.ToString(), StringComparison.Ordinal);
    }
}
