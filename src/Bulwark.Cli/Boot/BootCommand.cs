using System.CommandLine;
using System.Globalization;
using System.Text.Json;

using Bulwark.Contracts;
using Bulwark.Ipc;

namespace Bulwark.Cli.Boot;

/// <summary>bulwark-cli boot [--count N] [--json] [--dev]：显示最近几次开机的耗时（不需要提权）。</summary>
internal static class BootCommand
{
    internal const string NoBootsText = "开机性能日志中没有开机记录。";
    internal const string NoDegradationsText = "本次开机没有记录到拖慢项。";

    public static Command Create(Func<IBootClient> createClient)
    {
        var count = new Option<int>("--count")
        {
            Description = "最近几次开机（1–30）",
            DefaultValueFactory = _ => new BootPerformanceRequest().Count,
        };
        var json = new Option<bool>("--json") { Description = "以 JSON 输出" };
        var dev = new Option<bool>("--dev") { Description = "连接开发环境的服务" };
        var command = new Command("boot", "显示最近几次开机的耗时和拖慢开机的项目") { count, json, dev };
        command.SetAction((parseResult, cancellationToken) => RunAsync(
            parseResult.GetValue(count),
            parseResult.GetValue(json),
            parseResult.GetValue(dev),
            createClient(),
            Console.Out,
            Console.Error,
            cancellationToken));
        return command;
    }

    /// <summary>日志不可读时（文本输出）把原因写到 error 并返回 GeneralError；JSON 输出照常返回 0。</summary>
    internal static async Task<int> RunAsync(
        int count,
        bool asJson,
        bool development,
        IBootClient client,
        TextWriter output,
        TextWriter error,
        CancellationToken cancellationToken)
    {
        BootPerformanceInfo info;
        try
        {
            info = await client.GetAsync(count, development, cancellationToken);
        }
        catch (BulwarkRpcException ex)
        {
            await error.WriteLineAsync(ex.Code == RpcErrorCodes.ServiceUnavailable ? "无法连接壁垒服务。" : ex.Message);
            return ex.Code switch
            {
                RpcErrorCodes.ServiceUnavailable => ExitCodes.ServiceUnavailable,
                RpcErrorCodes.AccessDenied => ExitCodes.AccessDenied,
                _ => ExitCodes.GeneralError,
            };
        }
        catch (ServerIdentityException)
        {
            await error.WriteLineAsync("服务端身份校验失败。");
            return ExitCodes.GeneralError;
        }

        if (asJson)
        {
            await output.WriteLineAsync(JsonSerializer.Serialize(info, BulwarkJson.Options));
            return ExitCodes.Success;
        }

        if (!info.Available)
        {
            await error.WriteLineAsync($"无法读取开机性能日志：{info.UnavailableReason}");
            return ExitCodes.GeneralError;
        }

        await WriteTextAsync(info, output);
        return ExitCodes.Success;
    }

    internal static async Task WriteTextAsync(BootPerformanceInfo info, TextWriter output)
    {
        if (info.Boots.Count == 0)
        {
            await output.WriteLineAsync(NoBootsText);
            return;
        }

        await output.WriteLineAsync($"最近 {info.Boots.Count} 次开机：");
        foreach (var boot in info.Boots)
        {
            await output.WriteLineAsync(string.Create(
                CultureInfo.InvariantCulture,
                $"  {boot.BootStartedAt.ToLocalTime():yyyy-MM-dd HH:mm:ss}  总耗时 {Seconds(boot.BootTimeMs)}（主路径 {Seconds(boot.MainPathBootTimeMs)}，开机后 {Seconds(boot.PostBootTimeMs)}）"));
        }

        var latest = info.Boots[0];
        await output.WriteLineAsync();
        await output.WriteLineAsync("最近一次开机的拖慢项：");
        if (latest.Degradations.Count == 0)
        {
            await output.WriteLineAsync($"  {NoDegradationsText}");
            return;
        }

        foreach (var item in latest.Degradations)
        {
            var name = item.FriendlyName is { Length: > 0 } friendly && friendly != item.Name ? $"{friendly}（{item.Name}）" : item.Name;
            await output.WriteLineAsync($"  [{KindName(item.Kind)}] {name}：拖慢 {Seconds(item.DegradationTimeMs)}");
        }
    }

    internal static string Seconds(long milliseconds) =>
        string.Create(CultureInfo.InvariantCulture, $"{milliseconds / 1000.0:0.0} 秒");

    internal static string KindName(BootDegradationKindValue kind) => kind switch
    {
        BootDegradationKindValue.Application => "应用",
        BootDegradationKindValue.Driver => "驱动",
        BootDegradationKindValue.Service => "服务",
        _ => "其他",
    };
}
