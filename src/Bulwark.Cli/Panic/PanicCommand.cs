using System.CommandLine;
using System.Text.Json;

using Bulwark.Contracts;
using Bulwark.Ipc;

using Microsoft.Extensions.Logging;

namespace Bulwark.Cli.Panic;

/// <summary>
/// bulwark-cli panic [--reason &lt;文本&gt;] [--json] / panic --clear（需要提权，ADR-0004 §4）。
/// 先写标记（服务未运行也生效），再通过管理员管道让服务撤销全部改动。
/// </summary>
internal static partial class PanicCommand
{
    internal static readonly TimeSpan CallTimeout = TimeSpan.FromMinutes(10);

    private const string RecoverHint = "执行 bulwark-cli panic --clear 并重启服务可恢复。";

    public static Command Create(Func<PanicContext> createContext)
    {
        var reason = new Option<string?>("--reason") { Description = "触发原因（最多 200 字符）" };
        var clear = new Option<bool>("--clear") { Description = "删除紧急开关标记（需要重启服务才能恢复）" };
        var json = new Option<bool>("--json") { Description = "以 JSON 输出" };
        var command = new Command("panic", "紧急开关：完全禁用壁垒并撤销其做过的全部改动（需要管理员权限）") { reason, clear, json };
        command.SetAction((parseResult, cancellationToken) => parseResult.GetValue(clear)
            ? ClearAsync(createContext(), Console.Out, Console.Error, cancellationToken)
            : RunAsync(parseResult.GetValue(reason), parseResult.GetValue(json), createContext(), Console.Out, Console.Error, cancellationToken));
        return command;
    }

    internal static async Task<int> RunAsync(
        string? reason,
        bool asJson,
        PanicContext context,
        TextWriter output,
        TextWriter error,
        CancellationToken cancellationToken)
    {
        if (!context.Elevation.IsElevated)
        {
            await error.WriteLineAsync("请以管理员身份运行。");
            return ExitCodes.AccessDenied;
        }

        if (reason is { Length: > PanicRequest.MaxReasonLength })
        {
            await error.WriteLineAsync($"--reason 最多 {PanicRequest.MaxReasonLength} 个字符。");
            return ExitCodes.UsageError;
        }

        var flagWritten = await WriteFlagAsync(reason, context, cancellationToken);
        var report = new PanicReport { FlagWritten = flagWritten };
        int exitCode;
        try
        {
            var result = await context.Client.PanicAsync(reason, CallTimeout, cancellationToken);
            report = report with { ServiceReachable = true, Result = result };
            exitCode = result.FailedCount > 0 ? ExitCodes.PartialSuccess : ExitCodes.Success;
        }
        catch (BulwarkRpcException ex) when (ex.Code == RpcErrorCodes.ServiceUnavailable)
        {
            report = report with { Message = flagWritten ? "服务未运行；紧急开关标记已写入，服务下次启动时将处于完全禁用状态。" : "服务未运行，且紧急开关标记写入失败。" };
            exitCode = flagWritten ? ExitCodes.Success : ExitCodes.GeneralError;
        }
        catch (BulwarkRpcException ex) when (ex.Code == RpcErrorCodes.AccessDenied)
        {
            report = report with { Message = "拒绝访问：无法连接管理员通道。" };
            exitCode = ExitCodes.AccessDenied;
        }
        catch (BulwarkRpcException ex)
        {
            LogPanicCallFailed(context.Logger, ex);
            report = report with { Message = $"服务返回错误：{ex.Message}" };
            exitCode = ExitCodes.GeneralError;
        }
        catch (ServerIdentityException ex)
        {
            LogPanicCallFailed(context.Logger, ex);
            report = report with { Message = "检测到伪造的壁垒服务，已断开。紧急开关标记" + (flagWritten ? "已写入。" : "写入失败。") };
            exitCode = ExitCodes.GeneralError;
        }
        catch (TimeoutException)
        {
            report = report with { ServiceReachable = true, Message = "撤销仍在后台进行，可用 bulwark-cli status 查看。" };
            exitCode = ExitCodes.PartialSuccess;
        }

        await WriteReportAsync(report, asJson, output);
        return exitCode;
    }

    internal static async Task<int> ClearAsync(PanicContext context, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        if (!context.Elevation.IsElevated)
        {
            await error.WriteLineAsync("请以管理员身份运行。");
            return ExitCodes.AccessDenied;
        }

        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            context.Flag.Clear();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogFlagFailed(context.Logger, ex);
            await error.WriteLineAsync("删除紧急开关标记失败，详细信息见日志。");
            return ExitCodes.GeneralError;
        }

        await output.WriteLineAsync("已删除紧急开关标记。请重启壁垒服务以恢复（运行中的服务在重启前仍保持完全禁用）。");
        return ExitCodes.Success;
    }

    private static async Task<bool> WriteFlagAsync(string? reason, PanicContext context, CancellationToken cancellationToken)
    {
        try
        {
            // 配置目录不存在时先按 ADR-0005 §2 创建并加固，避免在普通用户可写的位置写标记
            if (!Directory.Exists(context.MachineConfigDirectory))
            {
                await context.DataRoot.ProvisionAsync(context.DataRootPath, cancellationToken);
            }

            context.Flag.Write(reason, context.TimeProvider.GetUtcNow());
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            LogFlagFailed(context.Logger, ex);
            return false;
        }
    }

    private static async Task WriteReportAsync(PanicReport report, bool asJson, TextWriter output)
    {
        if (asJson)
        {
            await output.WriteLineAsync(JsonSerializer.Serialize(report, BulwarkJson.Options));
            return;
        }

        await output.WriteLineAsync(report.FlagWritten ? "已写入紧急开关标记。" : "警告：紧急开关标记写入失败（详细信息见日志）。");
        if (report.Result is { } result)
        {
            await output.WriteLineAsync($"已进入完全禁用状态。撤销成功 {result.RevertedCount} 项，失败 {result.FailedCount} 项。");
            foreach (var item in result.Items.Where(i => !i.Succeeded))
            {
                await output.WriteLineAsync($"  失败：{item.Description}{(item.Error is null ? string.Empty : $"（{item.Error}）")}");
            }
        }

        if (report.Message is not null)
        {
            await output.WriteLineAsync(report.Message);
        }

        await output.WriteLineAsync(RecoverHint);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Writing or clearing the panic flag failed")]
    private static partial void LogFlagFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Panic call to the service failed")]
    private static partial void LogPanicCallFailed(ILogger logger, Exception exception);
}
