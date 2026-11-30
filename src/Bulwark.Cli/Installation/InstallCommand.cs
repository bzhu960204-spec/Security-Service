using System.CommandLine;

using Bulwark.Contracts;
using Bulwark.Ipc;
using Bulwark.Platform.Windows.Security;
using Bulwark.Platform.Windows.Services;

namespace Bulwark.Cli.Installation;

/// <summary>bulwark-cli install --from &lt;发布目录&gt;：安装壁垒服务（需要已提权）。任何一步失败都按相反顺序回滚。</summary>
internal static class InstallCommand
{
    internal const string EventLogName = "Application";
    internal static readonly TimeSpan ServiceStartTimeout = TimeSpan.FromSeconds(30);
    internal static readonly TimeSpan ServiceStopTimeout = TimeSpan.FromSeconds(30);
    internal static readonly TimeSpan ServerProbeTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan ServerProbeRetryDelay = TimeSpan.FromMilliseconds(500);

    private static readonly string[] RequiredExecutables =
        [BulwarkServiceInfo.ServiceExeName, BulwarkServiceInfo.DesktopExeName, BulwarkServiceInfo.CliExeName];

    public static Command Create(Func<InstallerContext> createContext)
    {
        var from = new Option<string>("--from") { Description = "发布目录（eng\\publish.cmd 的输出）", Required = true };
        var command = new Command("install", "安装壁垒服务（需要管理员权限）") { from };
        command.SetAction((parseResult, cancellationToken) => RunAsync(
            parseResult.GetRequiredValue(from),
            createContext(),
            Console.Out,
            Console.Error,
            cancellationToken));
        return command;
    }

    internal static async Task<int> RunAsync(
        string fromDirectory,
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

        if (!TryResolveSource(fromDirectory, out var source, out var problem))
        {
            await error.WriteLineAsync(problem);
            return ExitCodes.UsageError;
        }

        var missing = RequiredExecutables.Where(name => !File.Exists(Path.Combine(source, name))).ToArray();
        if (missing.Length > 0)
        {
            await error.WriteLineAsync($"发布目录中缺少：{string.Join("、", missing)}");
            return ExitCodes.UsageError;
        }

        if (!File.Exists(Path.Combine(source, "ui", "index.html")))
        {
            await error.WriteLineAsync("警告：发布目录中没有 ui\\index.html，界面将无法显示。继续安装。");
        }

        if (await context.Services.QueryAsync(BulwarkServiceInfo.ServiceName, cancellationToken) is not null)
        {
            await error.WriteLineAsync("壁垒服务已安装，请先卸载。");
            return ExitCodes.GeneralError;
        }

        InstallerLog.InstallStarted(context.Logger, source);
        var installer = new Installer(context, output);
        var serverInfo = await installer.RunAsync(source, cancellationToken);
        if (serverInfo is null)
        {
            if (installer.DataRootUntrusted)
            {
                await error.WriteLineAsync(
                    $"数据目录 {context.Layout.DataRoot} 已经存在，但不是由管理员创建的（可能被其他用户抢先创建），为安全起见拒绝接管。"
                    + "请确认其中没有需要保留的内容，以管理员身份删除该目录后重新安装。");
            }

            await error.WriteLineAsync(installer.RollbackSucceeded
                ? "安装失败，已撤销已完成的步骤。详细信息见日志。"
                : "安装失败，部分步骤未能撤销。详细信息见日志。");
            return ExitCodes.GeneralError;
        }

        InstallerLog.InstallCompleted(context.Logger, serverInfo.ProductVersion);
        await output.WriteLineAsync($"安装完成。服务版本：{serverInfo.ProductVersion}");
        return ExitCodes.Success;
    }

    // ADR-0006 §6：规范化后再判断，拒绝 UNC 与设备路径
    private static bool TryResolveSource(string fromDirectory, out string source, out string problem)
    {
        source = string.Empty;
        problem = string.Empty;
        if (string.IsNullOrWhiteSpace(fromDirectory) || fromDirectory.StartsWith(@"\\", StringComparison.Ordinal))
        {
            problem = "--from 必须是本机目录，不支持网络路径或设备路径。";
            return false;
        }

        try
        {
            source = Path.GetFullPath(fromDirectory);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            problem = "--from 不是有效的路径。";
            return false;
        }

        if (source.StartsWith(@"\\", StringComparison.Ordinal))
        {
            problem = "--from 必须是本机目录，不支持网络路径或设备路径。";
            return false;
        }

        if (!Directory.Exists(source))
        {
            problem = "找不到发布目录。";
            return false;
        }

        return true;
    }

    /// <summary>按顺序执行安装步骤，并记录每一步的撤销动作。</summary>
    private sealed class Installer(InstallerContext context, TextWriter output)
    {
        private readonly Stack<(string Step, Func<Task> Undo)> _undo = new();

        public bool RollbackSucceeded { get; private set; } = true;

        public bool DataRootUntrusted { get; private set; }

        public async Task<ServerInfo?> RunAsync(string source, CancellationToken cancellationToken)
        {
            var layout = context.Layout;
            var currentStep = string.Empty;
            try
            {
                currentStep = "copy files";
                await BeginAsync(currentStep, "复制文件");
                // 先登记撤销：复制中途失败也要清理已复制的部分
                _undo.Push((currentStep, () => context.Files.DeleteDirectoryAsync(layout.InstallDirectory, CancellationToken.None)));
                await context.Files.DeployAsync(source, layout.InstallDirectory, cancellationToken);
                InstallerLog.StepCompleted(context.Logger, currentStep);

                currentStep = "provision data root";
                await BeginAsync(currentStep, "创建数据目录");
                if (await context.DataRoot.ProvisionAsync(layout.DataRoot, cancellationToken))
                {
                    // 只删除本次新建的数据目录；已存在的数据保留
                    _undo.Push((currentStep, () => context.Files.DeleteDirectoryAsync(layout.DataRoot, CancellationToken.None)));
                }

                InstallerLog.StepCompleted(context.Logger, currentStep);

                currentStep = "create event log source";
                await BeginAsync(currentStep, "创建事件日志来源");
                if (await context.EventLogSources.SourceExistsAsync(BulwarkServiceInfo.EventLogSource, cancellationToken))
                {
                    InstallerLog.EventSourceAlreadyExists(context.Logger, BulwarkServiceInfo.EventLogSource);
                }
                else
                {
                    await context.EventLogSources.CreateSourceAsync(BulwarkServiceInfo.EventLogSource, EventLogName, cancellationToken);
                    _undo.Push((currentStep, () => context.EventLogSources.DeleteSourceAsync(BulwarkServiceInfo.EventLogSource, CancellationToken.None)));
                }

                InstallerLog.StepCompleted(context.Logger, currentStep);

                currentStep = "create service";
                await BeginAsync(currentStep, "创建服务");
                await context.Services.CreateAsync(ServiceCreationSpec.ForBulwark(layout.InstallDirectory), cancellationToken);
                _undo.Push((currentStep, () => context.Services.DeleteAsync(BulwarkServiceInfo.ServiceName, CancellationToken.None)));
                InstallerLog.StepCompleted(context.Logger, currentStep);

                currentStep = "start service";
                await BeginAsync(currentStep, "启动服务");
                // 先登记撤销：启动超时时服务可能仍处于“正在启动”
                _undo.Push((currentStep, () => context.Services.StopAsync(BulwarkServiceInfo.ServiceName, ServiceStopTimeout, CancellationToken.None)));
                await context.Services.StartAsync(BulwarkServiceInfo.ServiceName, ServiceStartTimeout, cancellationToken);
                InstallerLog.StepCompleted(context.Logger, currentStep);

                currentStep = "verify service";
                await BeginAsync(currentStep, "验证服务");
                var serverInfo = await ProbeServerAsync(cancellationToken);
                InstallerLog.StepCompleted(context.Logger, currentStep);
                return serverInfo;
            }
            catch (Exception ex)
            {
                // Cli 命令边界（ADR-0006）：任何失败都要回滚，详细信息只写日志
                InstallerLog.StepFailed(context.Logger, currentStep, ex);
                DataRootUntrusted = ex is UntrustedDataRootException;
                await output.WriteLineAsync("  失败，正在撤销……");
                await RollbackAsync();
                return null;
            }
        }

        private async Task BeginAsync(string step, string displayName)
        {
            InstallerLog.StepStarted(context.Logger, step);
            await output.WriteLineAsync($"- {displayName}");
        }

        // 同时验证 ADR-0003 §5 的服务端身份校验（SCM 进程号 + 映像路径）
        private async Task<ServerInfo> ProbeServerAsync(CancellationToken cancellationToken)
        {
            var started = context.TimeProvider.GetTimestamp();
            while (true)
            {
                try
                {
                    var info = await context.ServerInfo.GetServerInfoAsync(development: false, cancellationToken);
                    return info.ApiVersion == ApiInfo.Version
                        ? info
                        : throw new InvalidOperationException($"Server API version {info.ApiVersion} does not match client version {ApiInfo.Version}.");
                }
                catch (Exception ex) when (ex is BulwarkRpcException or ServerIdentityException
                    && context.TimeProvider.GetElapsedTime(started) < ServerProbeTimeout)
                {
                    InstallerLog.ServerNotReachableYet(context.Logger, ex);
                }

                await Task.Delay(ServerProbeRetryDelay, context.TimeProvider, cancellationToken);
            }
        }

        private async Task RollbackAsync()
        {
            while (_undo.TryPop(out var entry))
            {
                try
                {
                    await entry.Undo();
                    InstallerLog.RollbackStepCompleted(context.Logger, entry.Step);
                }
                catch (Exception ex)
                {
                    // 尽力而为：继续撤销其余步骤
                    RollbackSucceeded = false;
                    InstallerLog.RollbackStepFailed(context.Logger, entry.Step, ex);
                }
            }
        }
    }
}
