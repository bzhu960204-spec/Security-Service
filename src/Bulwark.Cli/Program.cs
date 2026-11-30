using System.CommandLine;

using Bulwark.Cli.Admin;
using Bulwark.Cli.Autostart;
using Bulwark.Cli.Boot;
using Bulwark.Cli.Compliance;
using Bulwark.Cli.Defender;
using Bulwark.Cli.Features;
using Bulwark.Cli.Installation;
using Bulwark.Cli.Logging;
using Bulwark.Cli.Mutations;
using Bulwark.Cli.Panic;
using Bulwark.Cli.Status;
using Bulwark.Cli.WhoAmI;
using Bulwark.Core;
using Bulwark.Core.Hosting;
using Bulwark.Platform.Windows.Diagnostics;
using Bulwark.Platform.Windows.Hosting;
using Bulwark.Platform.Windows.Safety;
using Bulwark.Platform.Windows.Security;
using Bulwark.Platform.Windows.Services;

using Microsoft.Extensions.Logging;

using var logging = CliLogging.Create(AppPaths.Create(ProcessRole.Cli, isDevelopment: false).LogDirectory);
var timeProvider = TimeProvider.System;

InstallerContext CreateInstallerContext() => new()
{
    Elevation = new ElevationInfo(),
    Services = new ServiceManager(timeProvider),
    DataRoot = new DataRootProvisioner(),
    EventLogSources = new EventLogSourceManager(),
    Files = new FileDeployer(),
    ServerInfo = new ServerInfoProbe(),
    Panic = new AdminPanicClient(),
    Layout = InstallLayout.ForCurrentMachine(),
    TimeProvider = timeProvider,
    Logger = logging.Factory.CreateLogger("Bulwark.Cli.Installation"),
};

PanicContext CreatePanicContext()
{
    var servicePaths = AppPaths.Create(ProcessRole.Service, isDevelopment: false);
    return new PanicContext
    {
        Elevation = new ElevationInfo(),
        Flag = new PanicFlag(servicePaths.MachineConfigDirectory),
        DataRoot = new DataRootProvisioner(),
        Client = new AdminPanicClient(),
        DataRootPath = servicePaths.DataRoot,
        MachineConfigDirectory = servicePaths.MachineConfigDirectory,
        TimeProvider = timeProvider,
        Logger = logging.Factory.CreateLogger("Bulwark.Cli.Panic"),
    };
}

AdminCommandContext CreateAdminContext(bool development) => new()
{
    Elevation = new ElevationInfo(),
    Connections = new CliConnectionFactory(),
    Output = Console.Out,
    Error = Console.Error,
    Development = development,
    Logger = logging.Factory.CreateLogger("Bulwark.Cli.Admin"),
};

var versionCommand = new Command("version", "显示壁垒版本号");
versionCommand.SetAction(_ => Console.WriteLine(ProductInfo.Version));

var rootCommand = new RootCommand("壁垒命令行工具")
{
    versionCommand,
    WhoAmICommand.Create(),
    StatusCommand.Create(() => new ServiceManager(timeProvider), () => new ServerInfoProbe()),
    InstallCommand.Create(CreateInstallerContext),
    UninstallCommand.Create(CreateInstallerContext),
    PanicCommand.Create(CreatePanicContext),
    ComplianceCommand.Create(() => new ComplianceClient()),
    DefenderCommand.Create(CreateAdminContext),
    AutostartCommand.Create(() => new AutostartClient()),
    BootCommand.Create(() => new BootClient()),
    FeatureCommand.Create(CreateAdminContext),
    MutationCommand.Create(CreateAdminContext),
};

return await rootCommand.Parse(args).InvokeAsync();
