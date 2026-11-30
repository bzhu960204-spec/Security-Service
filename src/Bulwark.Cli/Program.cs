using System.CommandLine;

using Bulwark.Cli.Installation;
using Bulwark.Cli.Logging;
using Bulwark.Cli.Status;
using Bulwark.Cli.WhoAmI;
using Bulwark.Core;
using Bulwark.Core.Hosting;
using Bulwark.Platform.Windows.Diagnostics;
using Bulwark.Platform.Windows.Hosting;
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
    Layout = InstallLayout.ForCurrentMachine(),
    TimeProvider = timeProvider,
    Logger = logging.Factory.CreateLogger("Bulwark.Cli.Installation"),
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
};

return await rootCommand.Parse(args).InvokeAsync();
