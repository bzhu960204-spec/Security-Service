using System.CommandLine;
using System.Text.Json;

using Bulwark.Contracts;
using Bulwark.Ipc;

namespace Bulwark.Cli.WhoAmI;

/// <summary>bulwark-cli whoami [--admin] [--dev] [--json]：显示服务端识别到的调用方身份。</summary>
internal static class WhoAmICommand
{
    public static Command Create()
    {
        var admin = new Option<bool>("--admin") { Description = "连接管理员通道（需要已提权）" };
        var dev = new Option<bool>("--dev") { Description = "连接开发环境的服务" };
        var json = new Option<bool>("--json") { Description = "以 JSON 输出" };
        var command = new Command("whoami", "显示服务端识别到的当前调用方身份") { admin, dev, json };
        command.SetAction((parseResult, cancellationToken) => RunAsync(
            parseResult.GetValue(admin),
            parseResult.GetValue(dev),
            parseResult.GetValue(json),
            Console.Out,
            Console.Error,
            cancellationToken));
        return command;
    }

    internal static async Task<int> RunAsync(
        bool admin,
        bool development,
        bool asJson,
        TextWriter output,
        TextWriter error,
        CancellationToken cancellationToken)
    {
        var options = new BulwarkClientOptions
        {
            Channel = admin ? PipeChannel.Admin : PipeChannel.User,
            Development = development,
        };

        try
        {
            await using var connection = await BulwarkClient.ConnectAsync(options, cancellationToken);
            var caller = await connection.User.WhoAmIAsync(cancellationToken);
            await WriteAsync(caller, asJson, output);
            return ExitCodes.Success;
        }
        catch (BulwarkRpcException ex)
        {
            await error.WriteLineAsync(FormatRpcError(ex));
            return ex.Code switch
            {
                RpcErrorCodes.AccessDenied => ExitCodes.AccessDenied,
                RpcErrorCodes.ServiceUnavailable => ExitCodes.ServiceUnavailable,
                _ => ExitCodes.GeneralError,
            };
        }
        catch (ServerIdentityException)
        {
            await error.WriteLineAsync("检测到伪造的壁垒服务，已断开。");
            return ExitCodes.GeneralError;
        }
    }

    private static async Task WriteAsync(CallerInfo caller, bool asJson, TextWriter output)
    {
        if (asJson)
        {
            await output.WriteLineAsync(JsonSerializer.Serialize(caller, BulwarkJson.Options));
            return;
        }

        await output.WriteLineAsync($"用户：{caller.UserName}");
        await output.WriteLineAsync($"SID：{caller.UserSid}");
        await output.WriteLineAsync($"已提权管理员：{(caller.IsElevatedAdministrator ? "是" : "否")}");
        await output.WriteLineAsync($"SYSTEM：{(caller.IsLocalSystem ? "是" : "否")}");
        await output.WriteLineAsync($"进程 ID：{caller.ProcessId}");
        await output.WriteLineAsync($"通道：{caller.Channel}");
    }

    // 只展示中文说明和关联 ID，不展示异常类型和堆栈（ADR-0006 §8）
    private static string FormatRpcError(BulwarkRpcException ex) =>
        string.IsNullOrEmpty(ex.CorrelationId) ? ex.Message : $"{ex.Message}（关联 ID：{ex.CorrelationId}）";
}
