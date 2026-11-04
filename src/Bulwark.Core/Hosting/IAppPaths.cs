namespace Bulwark.Core.Hosting;

public interface IAppPaths
{
    string DataRoot { get; }
    string DatabasePath { get; }
    string LogDirectory { get; }
    string BackupDirectory { get; }
    string MachineConfigDirectory { get; }
}
