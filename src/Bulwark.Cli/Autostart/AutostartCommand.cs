using System.CommandLine;
using System.Globalization;
using System.Text.Json;

using Bulwark.Contracts;
using Bulwark.Ipc;

namespace Bulwark.Cli.Autostart;

/// <summary>
/// bulwark-cli autostart list [--json] [--kind &lt;Kind&gt;] [--unsigned] [--dev]：通过用户管道列出自启动项（不需要提权）。
/// 文本输出每行“类型 | 位置 | 名称 | 签名（发布者）| 命令行”；--unsigned 只显示不是微软签名的项。
/// </summary>
internal static class AutostartCommand
{
    public static Command Create(Func<IAutostartClient> createClient)
    {
        var json = new Option<bool>("--json") { Description = "以 JSON 输出" };
        var kind = new Option<AutostartKindValue?>("--kind") { Description = "只显示一种类型，例如 RegistryRun、Service、ScheduledTask" };
        var unsigned = new Option<bool>("--unsigned") { Description = "只显示不是微软签名的项" };
        var dev = new Option<bool>("--dev") { Description = "连接开发环境的服务" };
        var list = new Command("list", "列出所有自启动项及其签名") { json, kind, unsigned, dev };
        list.SetAction((parseResult, cancellationToken) => RunListAsync(
            new ListOptions(parseResult.GetValue(json), parseResult.GetValue(kind), parseResult.GetValue(unsigned), parseResult.GetValue(dev)),
            createClient(),
            Console.Out,
            Console.Error,
            cancellationToken));
        return new Command("autostart", "自启动项") { list };
    }

    internal static async Task<int> RunListAsync(
        ListOptions options,
        IAutostartClient client,
        TextWriter output,
        TextWriter error,
        CancellationToken cancellationToken)
    {
        AutostartListInfo list;
        try
        {
            list = await client.GetEntriesAsync(options.Development, cancellationToken);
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

        var filtered = Filter(list, options.Kind, options.UnsignedOnly);
        if (options.Json)
        {
            await output.WriteLineAsync(JsonSerializer.Serialize(filtered, BulwarkJson.Options));
        }
        else
        {
            await WriteTextAsync(filtered, output);
        }

        return ExitCodes.Success;
    }

    /// <summary>--kind 同时过滤条目和错误；--unsigned 只保留不是微软签名的条目。</summary>
    internal static AutostartListInfo Filter(AutostartListInfo list, AutostartKindValue? kind, bool unsignedOnly) => list with
    {
        Entries = [.. list.Entries.Where(e => (kind is null || e.Kind == kind) && !(unsignedOnly && e.IsMicrosoft))],
        Errors = [.. list.Errors.Where(e => kind is null || e.Kind == kind)],
    };

    internal static async Task WriteTextAsync(AutostartListInfo list, TextWriter output)
    {
        await output.WriteLineAsync(string.Create(
            CultureInfo.InvariantCulture,
            $"共 {list.Entries.Count} 项（采集时间 {list.CollectedAt.ToLocalTime():yyyy-MM-dd HH:mm:ss}）"));
        foreach (var entry in list.Entries)
        {
            await output.WriteLineAsync(FormatEntry(entry));
        }

        if (list.Errors.Count > 0)
        {
            await output.WriteLineAsync();
            await output.WriteLineAsync("以下位置无法读取：");
            foreach (var sourceError in list.Errors)
            {
                var user = sourceError.UserName is { } name ? $"（{name}）" : string.Empty;
                await output.WriteLineAsync($"  {KindName(sourceError.Kind)}{user}：{sourceError.Reason}");
            }
        }
    }

    internal static string FormatEntry(AutostartEntryInfo entry) =>
        string.Join(" | ", KindName(entry.Kind), entry.Location, entry.Name, Signature(entry), entry.Command);

    internal static string Signature(AutostartEntryInfo entry)
    {
        var status = entry.SignatureStatus switch
        {
            SignatureStatusValue.Signed => entry.IsMicrosoft ? "微软签名" : "已签名",
            SignatureStatusValue.Unsigned => "未签名",
            SignatureStatusValue.Invalid => "签名无效",
            SignatureStatusValue.FileNotFound => "文件不存在",
            _ => "未知",
        };
        return entry.Publisher is { Length: > 0 } publisher ? $"{status}（{publisher}）" : status;
    }

    internal static string KindName(AutostartKindValue kind) => kind switch
    {
        AutostartKindValue.RegistryRun => "注册表 Run",
        AutostartKindValue.RegistryRunOnce => "注册表 RunOnce",
        AutostartKindValue.PolicyRun => "策略 Run",
        AutostartKindValue.StartupFolder => "启动文件夹",
        AutostartKindValue.Service => "服务",
        AutostartKindValue.Driver => "驱动",
        AutostartKindValue.ScheduledTask => "计划任务",
        AutostartKindValue.Winlogon => "Winlogon",
        AutostartKindValue.ImageHijack => "映像劫持",
        AutostartKindValue.AppInitDlls => "AppInit_DLLs",
        _ => kind.ToString(),
    };

    internal sealed record ListOptions(bool Json, AutostartKindValue? Kind, bool UnsignedOnly, bool Development);
}
