using Bulwark.Core.Hosting;
using Bulwark.Platform.Windows.Hosting;

namespace Bulwark.Platform.Windows.Tests.Hosting;

public sealed class AppPathsTests
{
    private const string DataRoot = @"C:\test\data-root";
    private const string LocalAppData = @"C:\test\local";
    private const string MachineConfig = @"C:\test\programdata\Bulwark\config";

    private static AppPaths Create(ProcessRole role) =>
        AppPaths.CreateForTest(role, DataRoot, LocalAppData, MachineConfig);

    [Fact]
    public void Service_Always_UsesGivenDataRoot()
    {
        var paths = Create(ProcessRole.Service);

        Assert.Equal(DataRoot, paths.DataRoot);
        Assert.Equal(Path.Combine(DataRoot, "data", "bulwark.db"), paths.DatabasePath);
        Assert.Equal(Path.Combine(DataRoot, "logs"), paths.LogDirectory);
        Assert.Equal(Path.Combine(DataRoot, "backup"), paths.BackupDirectory);
        Assert.Equal(MachineConfig, paths.MachineConfigDirectory);
    }

    [Theory]
    [InlineData(ProcessRole.Desktop)]
    [InlineData(ProcessRole.Cli)]
    public void UserProcess_Always_UsesLocalAppDataAndHidesServiceOnlyPaths(ProcessRole role)
    {
        var paths = Create(role);
        var root = Path.Combine(LocalAppData, "Bulwark");

        Assert.Equal(root, paths.DataRoot);
        Assert.Equal(Path.Combine(root, "logs"), paths.LogDirectory);
        Assert.Equal(MachineConfig, paths.MachineConfigDirectory);
        Assert.Throws<InvalidOperationException>(() => paths.DatabasePath);
        Assert.Throws<InvalidOperationException>(() => paths.BackupDirectory);
    }

    [Fact]
    public void Create_ServiceProduction_UsesProgramData()
    {
        var programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);

        var paths = AppPaths.Create(ProcessRole.Service, isDevelopment: false);

        Assert.Equal(Path.Combine(programData, "Bulwark"), paths.DataRoot);
        Assert.Equal(Path.Combine(programData, "Bulwark", "config"), paths.MachineConfigDirectory);
    }

    [Fact]
    public void Create_ServiceDevelopment_UsesLocalAppDataDevButKeepsMachineConfig()
    {
        var programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        var paths = AppPaths.Create(ProcessRole.Service, isDevelopment: true);

        Assert.Equal(Path.Combine(localAppData, "Bulwark", "dev"), paths.DataRoot);
        Assert.Equal(Path.Combine(programData, "Bulwark", "config"), paths.MachineConfigDirectory);
    }

    [Theory]
    [InlineData(ProcessRole.Desktop)]
    [InlineData(ProcessRole.Cli)]
    public void Create_UserProcess_UsesLocalAppData(ProcessRole role)
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        var paths = AppPaths.Create(role, isDevelopment: true);

        Assert.Equal(Path.Combine(localAppData, "Bulwark"), paths.DataRoot);
        Assert.Equal(Path.Combine(localAppData, "Bulwark", "logs"), paths.LogDirectory);
    }
}
