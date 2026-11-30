using System.CommandLine;
using System.Globalization;
using System.Text.Json;

using Bulwark.Contracts;
using Bulwark.Ipc;
using Bulwark.Platform.Windows.Services;

namespace Bulwark.Cli.Status;

/// <summary>bulwark-cli status [--json] [--dev]：服务安装状态与管道连通性（不需要提权）。命令本身成功即返回 0。</summary>
internal static class StatusCommand
{
    internal const string ServiceUnavailableReason = "服务不可用";
    internal const string AccessDeniedReason = "拒绝访问";
    internal const string ServerIdentityReason = "服务端身份校验失败";
    internal const string VersionMismatchReason = "版本不一致";

    public static Command Create(Func<IServiceManager> createServiceManager, Func<IServerInfoProbe> createProbe)
    {
        var json = new Option<bool>("--json") { Description = "以 JSON 输出" };
        var dev = new Option<bool>("--dev") { Description = "连接开发环境的服务" };
        var command = new Command("status", "显示壁垒服务的安装与运行状态") { json, dev };
        command.SetAction((parseResult, cancellationToken) => RunAsync(
            parseResult.GetValue(json),
            parseResult.GetValue(dev),
            createServiceManager(),
            createProbe(),
            Console.Out,
            cancellationToken));
        return command;
    }

    internal static async Task<int> RunAsync(
        bool asJson,
        bool development,
        IServiceManager services,
        IServerInfoProbe probe,
        TextWriter output,
        CancellationToken cancellationToken)
    {
        var service = await services.QueryAsync(BulwarkServiceInfo.ServiceName, cancellationToken);
        var ipc = await ProbeAsync(probe, development, cancellationToken);
        var report = new StatusReport
        {
            Installed = service is not null,
            State = service?.State,
            StartType = service?.StartType,
            BinaryPath = service?.BinaryPath,
            Ipc = ipc,
            Safety = ipc.Reachable ? await ProbeSafetyAsync(probe, development, cancellationToken) : null,
        };

        if (asJson)
        {
            await output.WriteLineAsync(JsonSerializer.Serialize(report, BulwarkJson.Options));
        }
        else
        {
            await WriteTextAsync(report, output);
        }

        return ExitCodes.Success;
    }

    private static async Task<SafetyStatus?> ProbeSafetyAsync(IServerInfoProbe probe, bool development, CancellationToken cancellationToken)
    {
        try
        {
            return await probe.GetSafetyStatusAsync(development, cancellationToken);
        }
        catch (Exception ex) when (ex is BulwarkRpcException or ServerIdentityException)
        {
            // 两次连接之间服务停止等情况：只是不显示安全状态
            return null;
        }
    }

    private static async Task<IpcStatus> ProbeAsync(IServerInfoProbe probe, bool development, CancellationToken cancellationToken)
    {
        try
        {
            var info = await probe.GetServerInfoAsync(development, cancellationToken);
            return info.ApiVersion == ApiInfo.Version
                ? new IpcStatus { Reachable = true, Error = null, ServerInfo = info }
                : new IpcStatus { Reachable = false, Error = VersionMismatchReason, ServerInfo = info };
        }
        catch (BulwarkRpcException ex)
        {
            var reason = ex.Code switch
            {
                RpcErrorCodes.ServiceUnavailable => ServiceUnavailableReason,
                RpcErrorCodes.AccessDenied => AccessDeniedReason,
                RpcErrorCodes.VersionMismatch => VersionMismatchReason,
                _ => ex.Message,
            };
            return new IpcStatus { Reachable = false, Error = reason, ServerInfo = null };
        }
        catch (ServerIdentityException)
        {
            return new IpcStatus { Reachable = false, Error = ServerIdentityReason, ServerInfo = null };
        }
    }

    private static async Task WriteTextAsync(StatusReport report, TextWriter output)
    {
        if (report.Installed)
        {
            await output.WriteLineAsync("服务：已安装");
            await output.WriteLineAsync($"状态：{report.State}");
            await output.WriteLineAsync($"启动类型：{report.StartType}");
            await output.WriteLineAsync($"程序路径：{report.BinaryPath}");
        }
        else
        {
            await output.WriteLineAsync("服务：未安装");
        }

        if (report.Ipc is { Reachable: true, ServerInfo: { } info })
        {
            await output.WriteLineAsync(string.Create(
                CultureInfo.InvariantCulture,
                $"通信：正常（版本 {info.ProductVersion}，环境 {info.Environment}，已运行 {info.UptimeSeconds} 秒）"));
        }
        else
        {
            await output.WriteLineAsync($"通信：失败（{report.Ipc.Error}）");
        }

        if (report.Safety is { } safety)
        {
            await output.WriteLineAsync($"安全上限：{SafetyText.Describe(safety.Ceiling)}（{safety.Ceiling}）");
            if (safety.PanicInProgress)
            {
                await output.WriteLineAsync("紧急开关：撤销仍在进行");
            }

            if (safety.DegradedMode)
            {
                await output.WriteLineAsync("降级模式：数据目录不受信任");
            }

            foreach (var source in safety.Sources)
            {
                var value = source.Ceiling is { } ceiling ? ceiling.ToString() : "-";
                await output.WriteLineAsync($"  {SafetyText.SourceName(source.Name)}：{value}（{source.Detail}）");
            }
        }
    }
}
