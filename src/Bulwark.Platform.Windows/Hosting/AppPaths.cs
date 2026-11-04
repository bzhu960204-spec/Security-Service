using Bulwark.Core.Hosting;

namespace Bulwark.Platform.Windows.Hosting;

/// <summary>按 ADR-0005 §1 计算各进程的数据路径。只计算路径，不创建目录。</summary>
public sealed class AppPaths : IAppPaths
{
    private const string ProductFolder = "Bulwark";

    private readonly ProcessRole _role;

    private AppPaths(ProcessRole role, string dataRoot, string machineConfigDirectory)
    {
        _role = role;
        DataRoot = dataRoot;
        MachineConfigDirectory = machineConfigDirectory;
    }

    public string DataRoot { get; }

    public string DatabasePath => RequireService(nameof(DatabasePath), Path.Combine(DataRoot, "data", "bulwark.db"));

    public string LogDirectory => Path.Combine(DataRoot, "logs");

    public string BackupDirectory => RequireService(nameof(BackupDirectory), Path.Combine(DataRoot, "backup"));

    public string MachineConfigDirectory { get; }

    public static AppPaths Create(ProcessRole role, bool isDevelopment)
    {
        var programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        var dataRoot = (role, isDevelopment) switch
        {
            (ProcessRole.Service, false) => Path.Combine(programData, ProductFolder),
            (ProcessRole.Service, true) => Path.Combine(localAppData, ProductFolder, "dev"),
            _ => Path.Combine(localAppData, ProductFolder),
        };

        return new AppPaths(role, dataRoot, Path.Combine(programData, ProductFolder, "config"));
    }

    /// <summary>测试用：Service 角色使用 <paramref name="dataRoot"/>；Desktop / Cli 使用 <paramref name="localAppData"/> 下的 Bulwark 目录。</summary>
    public static AppPaths CreateForTest(ProcessRole role, string dataRoot, string localAppData, string machineConfigDirectory)
    {
        var root = role == ProcessRole.Service ? dataRoot : Path.Combine(localAppData, ProductFolder);
        return new AppPaths(role, root, machineConfigDirectory);
    }

    private string RequireService(string name, string value) =>
        _role == ProcessRole.Service
            ? value
            : throw new InvalidOperationException($"{name} is only available to the service process (current role: {_role}).");
}
