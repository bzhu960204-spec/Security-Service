using Bulwark.Platform.Windows.Services;

using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Bulwark.Cli.Tests.Installation;

public sealed class UninstallCommandTests
{
    private const string ServiceName = BulwarkServiceInfo.ServiceName;

    [Fact]
    public async Task Uninstall_NotElevated_ReturnsAccessDeniedWithoutChanges()
    {
        using var fixture = new InstallerFixture(elevated: false);

        var exitCode = await fixture.UninstallAsync(purgeData: true);

        Assert.Equal(ExitCodes.AccessDenied, exitCode);
        fixture.AssertNoMutations();
    }

    [Fact]
    public async Task Uninstall_RunFromInstallDirectoryWithoutKeepFiles_ReturnsErrorWithoutChanges()
    {
        using var fixture = new InstallerFixture(cliDirectory: InstallerFixture.InstallDirectory + @"\");

        var exitCode = await fixture.UninstallAsync();

        Assert.Equal(ExitCodes.GeneralError, exitCode);
        Assert.Contains("--keep-files", fixture.Error.ToString(), StringComparison.Ordinal);
        fixture.AssertNoMutations();
    }

    [Fact]
    public async Task Uninstall_RunFromInstallDirectoryWithKeepFiles_KeepsProgramFiles()
    {
        using var fixture = new InstallerFixture(cliDirectory: InstallerFixture.InstallDirectory);
        fixture.Services.QueryAsync(ServiceName, Arg.Any<CancellationToken>()).Returns(new ServiceDetails("Running", "Automatic", null));

        var exitCode = await fixture.UninstallAsync(keepFiles: true);

        Assert.Equal(ExitCodes.Success, exitCode);
        await fixture.Services.Received(1).DeleteAsync(ServiceName, Arg.Any<CancellationToken>());
        await fixture.Files.DidNotReceive().DeleteDirectoryAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Uninstall_StopServiceFails_ContinuesAndReturnsPartialSuccess()
    {
        using var fixture = new InstallerFixture();
        fixture.Services.QueryAsync(ServiceName, Arg.Any<CancellationToken>()).Returns(new ServiceDetails("Running", "Automatic", null));
        fixture.Services.StopAsync(ServiceName, Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new TimeoutException("boom"));
        fixture.EventLogSources.SourceExistsAsync(BulwarkServiceInfo.EventLogSource, Arg.Any<CancellationToken>()).Returns(true);

        var exitCode = await fixture.UninstallAsync(purgeData: true);

        Assert.Equal(ExitCodes.PartialSuccess, exitCode);
        Received.InOrder(() =>
        {
            fixture.Services.DeleteAsync(ServiceName, Arg.Any<CancellationToken>());
            fixture.EventLogSources.DeleteSourceAsync(BulwarkServiceInfo.EventLogSource, Arg.Any<CancellationToken>());
            fixture.Files.DeleteDirectoryAsync(InstallerFixture.InstallDirectory, Arg.Any<CancellationToken>());
            fixture.Files.DeleteDirectoryAsync(InstallerFixture.DataRootPath, Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task Uninstall_ServiceInstalled_PanicsBeforeStoppingAndPanicFailureOnlyWarns()
    {
        using var fixture = new InstallerFixture();
        fixture.Services.QueryAsync(ServiceName, Arg.Any<CancellationToken>()).Returns(new ServiceDetails("Running", "Automatic", null));
        fixture.Panic.PanicAsync(Arg.Any<string?>(), Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new TimeoutException("slow"));

        var exitCode = await fixture.UninstallAsync();

        Assert.Equal(ExitCodes.Success, exitCode);
        Received.InOrder(() =>
        {
            fixture.Panic.PanicAsync("卸载", Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>());
            fixture.Services.StopAsync(ServiceName, Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>());
            fixture.Services.DeleteAsync(ServiceName, Arg.Any<CancellationToken>());
        });
        Assert.Contains("警告", fixture.Output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Uninstall_ServiceNotInstalled_DoesNotCallPanic()
    {
        using var fixture = new InstallerFixture();

        await fixture.UninstallAsync();

        await fixture.Panic.DidNotReceive().PanicAsync(Arg.Any<string?>(), Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Uninstall_ServiceNotInstalled_CleansFilesAndReturnsSuccess()
    {
        using var fixture = new InstallerFixture();

        var exitCode = await fixture.UninstallAsync();

        Assert.Equal(ExitCodes.Success, exitCode);
        await fixture.Services.DidNotReceive().StopAsync(Arg.Any<string>(), Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>());
        await fixture.Services.DidNotReceive().DeleteAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
        await fixture.Files.Received(1).DeleteDirectoryAsync(InstallerFixture.InstallDirectory, Arg.Any<CancellationToken>());
        await fixture.Files.DidNotReceive().DeleteDirectoryAsync(InstallerFixture.DataRootPath, Arg.Any<CancellationToken>());
    }
}
