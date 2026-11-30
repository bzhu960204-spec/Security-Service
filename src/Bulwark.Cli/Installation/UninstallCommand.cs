using System.CommandLine;

using Bulwark.Platform.Windows.Services;

namespace Bulwark.Cli.Installation;

/// <summary>bulwark-cli uninstall [--purge-data] [--keep-files]：卸载壁垒服务（需要已提权）。尽力而为，有失败时退出码 5。</summary>
internal static class UninstallCommand
{
    public static Command Create(Func<InstallerContext> createContext)
    {
        var purgeData = new Option<bool>("--purge-data") { Description = "同时删除数据目录（%ProgramData%\\Bulwark）" };
        var keepFiles = new Option<bool>("--keep-files") { Description = "保留安装目录中的程序文件" };
        var command = new Command("uninstall", "卸载壁垒服务（需要管理员权限）") { purgeData, keepFiles };
        command.SetAction((parseResult, cancellationToken) => RunAsync(
            parseResult.GetValue(purgeData),
            parseResult.GetValue(keepFiles),
            createContext(),
            Console.Out,
            Console.Error,
            cancellationToken));
        return command;
    }

    internal static async Task<int> RunAsync(
        bool purgeData,
        bool keepFiles,
        InstallerContext context,
        TextWriter output,
        TextWriter error,
        CancellationToken cancellationToken)
    {
        if (!context.Elevation.IsElevated)
        {
            await error.WriteLineAsync("请以管理员身份运行。");
            return ExitCodes.AccessDenied;
        }

        var layout = context.Layout;
        if (!keepFiles && layout.IsCliInsideInstallDirectory())
        {
            await error.WriteLineAsync("请从安装目录以外的位置运行卸载，或使用 --keep-files。");
            return ExitCodes.GeneralError;
        }

        InstallerLog.UninstallStarted(context.Logger, purgeData, keepFiles);
        var steps = new UninstallSteps(context, output);

        var installed = false;
        await steps.RunAsync("query service", "检查服务", async () =>
            installed = await context.Services.QueryAsync(BulwarkServiceInfo.ServiceName, cancellationToken) is not null);

        if (installed)
        {
            await steps.RunAsync("stop service", "停止服务", () =>
                context.Services.StopAsync(BulwarkServiceInfo.ServiceName, InstallCommand.ServiceStopTimeout, cancellationToken));
            await steps.RunAsync("delete service", "删除服务", () =>
                context.Services.DeleteAsync(BulwarkServiceInfo.ServiceName, cancellationToken));
        }
        else if (steps.FailureCount == 0)
        {
            await output.WriteLineAsync("- 壁垒服务未安装，跳过服务相关步骤");
        }

        await steps.RunAsync("delete event log source", "删除事件日志来源", async () =>
        {
            if (await context.EventLogSources.SourceExistsAsync(BulwarkServiceInfo.EventLogSource, cancellationToken))
            {
                await context.EventLogSources.DeleteSourceAsync(BulwarkServiceInfo.EventLogSource, cancellationToken);
            }
        });

        if (!keepFiles)
        {
            await steps.RunAsync("delete install directory", "删除程序文件", () =>
                context.Files.DeleteDirectoryAsync(layout.InstallDirectory, cancellationToken));
        }

        if (purgeData)
        {
            await steps.RunAsync("delete data root", "删除数据目录", () =>
                context.Files.DeleteDirectoryAsync(layout.DataRoot, cancellationToken));
        }

        InstallerLog.UninstallFinished(context.Logger, steps.FailureCount);
        if (steps.FailureCount > 0)
        {
            await error.WriteLineAsync($"卸载未完全成功：{steps.FailureCount} 个步骤失败。详细信息见日志。");
            return ExitCodes.PartialSuccess;
        }

        await output.WriteLineAsync("卸载完成。");
        return ExitCodes.Success;
    }

    private sealed class UninstallSteps(InstallerContext context, TextWriter output)
    {
        public int FailureCount { get; private set; }

        public async Task RunAsync(string step, string displayName, Func<Task> action)
        {
            await output.WriteLineAsync($"- {displayName}");
            try
            {
                await action();
                InstallerLog.UninstallStepCompleted(context.Logger, step);
            }
            catch (Exception ex)
            {
                // 尽力而为（Cli 命令边界，ADR-0006）：记录后继续执行后续步骤
                FailureCount++;
                InstallerLog.UninstallStepFailed(context.Logger, step, ex);
                await output.WriteLineAsync("  失败");
            }
        }
    }
}
