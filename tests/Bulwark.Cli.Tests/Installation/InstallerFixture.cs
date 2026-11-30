using Bulwark.Cli.Installation;
using Bulwark.Cli.Panic;
using Bulwark.Cli.Status;
using Bulwark.Contracts;
using Bulwark.Platform.Windows.Diagnostics;
using Bulwark.Platform.Windows.Security;
using Bulwark.Platform.Windows.Services;
using Bulwark.Testing;

using Microsoft.Extensions.Logging.Abstractions;

using NSubstitute;

namespace Bulwark.Cli.Tests.Installation;

/// <summary>全部系统能力都是替身；发布目录是临时目录中的空文件。</summary>
internal sealed class InstallerFixture : IDisposable
{
    public const string InstallDirectory = @"C:\fake\Program Files\Bulwark";
    public const string DataRootPath = @"C:\fake\ProgramData\Bulwark";

    private readonly TempDirectory _publish = TempDirectory.Create();

    public InstallerFixture(bool elevated = true, string cliDirectory = @"C:\fake\downloads")
    {
        foreach (var name in new[] { BulwarkServiceInfo.ServiceExeName, BulwarkServiceInfo.DesktopExeName, BulwarkServiceInfo.CliExeName })
        {
            File.WriteAllBytes(Path.Combine(_publish.Path, name), []);
        }

        Elevation.IsElevated.Returns(elevated);
        Panic.PanicAsync(Arg.Any<string?>(), Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>())
            .Returns(new PanicResult { RevertedCount = 0, FailedCount = 0, Items = [] });
        Services.QueryAsync(BulwarkServiceInfo.ServiceName, Arg.Any<CancellationToken>()).Returns((ServiceDetails?)null);
        DataRoot.ProvisionAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(true);
        EventLogSources.SourceExistsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(false);
        ServerInfo.GetServerInfoAsync(Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns(new ServerInfo
        {
            ProductVersion = "0.1.0",
            ApiVersion = ApiInfo.Version,
            Environment = "Production",
            StartedAtUtc = DateTimeOffset.UnixEpoch,
            UptimeSeconds = 1,
        });

        Context = new InstallerContext
        {
            Elevation = Elevation,
            Services = Services,
            DataRoot = DataRoot,
            EventLogSources = EventLogSources,
            Files = Files,
            ServerInfo = ServerInfo,
            Panic = Panic,
            Layout = new InstallLayout(InstallDirectory, DataRootPath, cliDirectory),
            TimeProvider = TimeProvider.System,
            Logger = NullLogger.Instance,
        };
    }

    public IElevationInfo Elevation { get; } = Substitute.For<IElevationInfo>();

    public IServiceManager Services { get; } = Substitute.For<IServiceManager>();

    public IDataRootProvisioner DataRoot { get; } = Substitute.For<IDataRootProvisioner>();

    public IEventLogSourceManager EventLogSources { get; } = Substitute.For<IEventLogSourceManager>();

    public IFileDeployer Files { get; } = Substitute.For<IFileDeployer>();

    public IServerInfoProbe ServerInfo { get; } = Substitute.For<IServerInfoProbe>();

    public IAdminPanicClient Panic { get; } = Substitute.For<IAdminPanicClient>();

    public InstallerContext Context { get; }

    public string PublishDirectory => _publish.Path;

    public StringWriter Output { get; } = new();

    public StringWriter Error { get; } = new();

    public Task<int> InstallAsync() =>
        InstallCommand.RunAsync(PublishDirectory, Context, Output, Error, TestContext.Current.CancellationToken);

    public Task<int> UninstallAsync(bool purgeData = false, bool keepFiles = false) =>
        UninstallCommand.RunAsync(purgeData, keepFiles, Context, Output, Error, TestContext.Current.CancellationToken);

    /// <summary>没有调用任何会改动系统的方法。</summary>
    public void AssertNoMutations()
    {
        Files.DidNotReceive().DeployAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        Files.DidNotReceive().DeleteDirectoryAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
        DataRoot.DidNotReceive().ProvisionAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
        EventLogSources.DidNotReceive().CreateSourceAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        EventLogSources.DidNotReceive().DeleteSourceAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
        Services.DidNotReceive().CreateAsync(Arg.Any<ServiceCreationSpec>(), Arg.Any<CancellationToken>());
        Services.DidNotReceive().DeleteAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
        Services.DidNotReceive().StartAsync(Arg.Any<string>(), Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>());
        Services.DidNotReceive().StopAsync(Arg.Any<string>(), Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>());
    }

    public void Dispose()
    {
        Output.Dispose();
        Error.Dispose();
        _publish.Dispose();
    }
}
