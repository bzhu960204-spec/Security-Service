using System.CommandLine;
using System.Globalization;
using System.Text.Json;

using Bulwark.Cli.Admin;
using Bulwark.Contracts;
using Bulwark.Ipc;

namespace Bulwark.Cli.Defender;

/// <summary>
/// bulwark-cli defender status [--json] [--dev]、defender scan --quick | --full [--dev]、defender update [--dev]（用户管道，不需要提权）；
/// defender scan --custom &lt;目录&gt; [--dev]、defender threats [--json] [--dev]（需要提权）。
/// 结果：Applied / Simulated → 0；Skipped、Failed → 1；服务端拒绝（Conflict、RateLimited 等）→ 1 并打印服务端消息。
/// </summary>
internal static class DefenderCommand
{
    internal const string ScanUsageText = "请指定且只指定一种扫描：--quick、--full 或 --custom <目录>。";
    internal const string ScanStartedText = "已开始扫描，可用 defender status 查看进度。";
    internal const string UpdateStartedText = "已开始更新病毒库，可用 defender status 查看进度。";
    internal const string SkippedText = "壁垒已完全禁用，未执行。";
    internal const string NoThreatsText = "没有威胁记录。";

    public static Command Create(Func<bool, AdminCommandContext> createContext)
    {
        var json = new Option<bool>("--json") { Description = "以 JSON 输出" };
        var statusDev = DevOption();
        var status = new Command("status", "显示 Defender 防护状态") { json, statusDev };
        status.SetAction((parseResult, cancellationToken) =>
            StatusAsync(parseResult.GetValue(json), createContext(parseResult.GetValue(statusDev)), cancellationToken));

        var quick = new Option<bool>("--quick") { Description = "快速扫描" };
        var full = new Option<bool>("--full") { Description = "全盘扫描" };
        var custom = new Option<string>("--custom") { Description = "扫描指定目录（需要管理员权限），必须是盘符开头的完整路径" };
        var scanDev = DevOption();
        var scan = new Command("scan", "发起 Defender 扫描") { quick, full, custom, scanDev };
        scan.SetAction((parseResult, cancellationToken) => ScanAsync(
            parseResult.GetValue(quick),
            parseResult.GetValue(full),
            parseResult.GetValue(custom),
            createContext(parseResult.GetValue(scanDev)),
            cancellationToken));

        var updateDev = DevOption();
        var update = new Command("update", "更新 Defender 病毒库") { updateDev };
        update.SetAction((parseResult, cancellationToken) => UpdateAsync(createContext(parseResult.GetValue(updateDev)), cancellationToken));

        var threatsJson = new Option<bool>("--json") { Description = "以 JSON 输出" };
        var threatsDev = DevOption();
        var threats = new Command("threats", "列出 Defender 威胁记录及受影响的文件（需要管理员权限）") { threatsJson, threatsDev };
        threats.SetAction((parseResult, cancellationToken) =>
            ThreatsAsync(parseResult.GetValue(threatsJson), createContext(parseResult.GetValue(threatsDev)), cancellationToken));

        return new Command("defender", "Microsoft Defender 状态与操作") { status, scan, update, threats };
    }

    /// <summary>完整威胁记录含其他用户目录中的文件路径，只能经管理员管道读取（ADR-0009 §6）。</summary>
    internal static Task<int> ThreatsAsync(bool asJson, AdminCommandContext context, CancellationToken cancellationToken) =>
        AdminCommandRunner.RunAsync(
            context,
            async (admin, token) =>
            {
                var threats = await admin.GetDefenderThreatDetailsAsync(token);
                if (asJson)
                {
                    await context.Output.WriteLineAsync(JsonSerializer.Serialize(threats, BulwarkJson.Options));
                    return ExitCodes.Success;
                }

                if (threats.Count == 0)
                {
                    await context.Output.WriteLineAsync(NoThreatsText);
                    return ExitCodes.Success;
                }

                foreach (var threat in threats)
                {
                    await context.Output.WriteLineAsync(
                        $"{Time(threat.DetectedAt)}  {threat.ThreatName}  {threat.ActionTaken ?? "状态未知"}{(threat.IsActive ? "（仍处于活动状态）" : string.Empty)}");
                    foreach (var resource in threat.Resources)
                    {
                        await context.Output.WriteLineAsync($"    {resource}");
                    }
                }

                return ExitCodes.Success;
            },
            cancellationToken);

    internal static Task<int> StatusAsync(bool asJson, AdminCommandContext context, CancellationToken cancellationToken) =>
        AdminCommandRunner.RunUserAsync(
            context,
            async (user, token) =>
            {
                var status = await user.GetDefenderStatusAsync(token);
                if (asJson)
                {
                    await context.Output.WriteLineAsync(JsonSerializer.Serialize(status, BulwarkJson.Options));
                }
                else
                {
                    await WriteStatusAsync(status, context.Output);
                }

                return ExitCodes.Success;
            },
            cancellationToken);

    internal static async Task<int> ScanAsync(bool quick, bool full, string? customPath, AdminCommandContext context, CancellationToken cancellationToken)
    {
        var selected = (quick ? 1 : 0) + (full ? 1 : 0) + (customPath is not null ? 1 : 0);
        if (selected != 1 || customPath is { Length: 0 })
        {
            await context.Error.WriteLineAsync(ScanUsageText);
            return ExitCodes.UsageError;
        }

        if (customPath is not null)
        {
            // 路径原样交给服务，由服务按自己的视角完整校验（ADR-0009 §5.2）
            return await AdminCommandRunner.RunAsync(
                context,
                async (admin, token) => await ReportAsync(
                    await admin.StartDefenderCustomScanAsync(new CustomScanRequest { Path = customPath }, token),
                    ScanStartedText,
                    context),
                cancellationToken);
        }

        var kind = quick ? DefenderScanKind.Quick : DefenderScanKind.Full;
        return await AdminCommandRunner.RunUserAsync(
            context,
            async (user, token) => await ReportAsync(
                await user.StartDefenderScanAsync(new StartDefenderScanRequest { Kind = kind }, token),
                ScanStartedText,
                context),
            cancellationToken);
    }

    internal static Task<int> UpdateAsync(AdminCommandContext context, CancellationToken cancellationToken) =>
        AdminCommandRunner.RunUserAsync(
            context,
            async (user, token) => await ReportAsync(await user.UpdateDefenderSignaturesAsync(token), UpdateStartedText, context),
            cancellationToken);

    internal static int MapDisposition(MutationDispositionValue disposition) => disposition switch
    {
        MutationDispositionValue.Applied or MutationDispositionValue.Simulated => ExitCodes.Success,
        _ => ExitCodes.GeneralError,
    };

    private static async Task<int> ReportAsync(MutationResult result, string appliedText, AdminCommandContext context)
    {
        switch (result.Disposition)
        {
            case MutationDispositionValue.Applied:
                await context.Output.WriteLineAsync(appliedText);
                break;
            case MutationDispositionValue.Skipped:
                await context.Error.WriteLineAsync(SkippedText);
                break;
            default:
                var message = result.Message is { Length: > 0 } text ? text : "未执行。";
                await (result.Disposition == MutationDispositionValue.Failed ? context.Error : context.Output).WriteLineAsync(message);
                break;
        }

        return MapDisposition(result.Disposition);
    }

    internal static async Task WriteStatusAsync(DefenderStatusInfo status, TextWriter output)
    {
        if (!status.Available)
        {
            await output.WriteLineAsync($"Defender 不可用：{status.UnavailableReason ?? "原因未知"}");
            return;
        }

        await output.WriteLineAsync($"运行模式：{status.AmRunningMode ?? "未知"}");
        await output.WriteLineAsync($"病毒防护：{OnOff(status.AntivirusEnabled)}");
        await output.WriteLineAsync($"实时保护：{OnOff(status.RealTimeProtectionEnabled)}");
        await output.WriteLineAsync($"行为监控：{OnOff(status.BehaviorMonitorEnabled)}");
        await output.WriteLineAsync($"篡改防护：{(status.IsTamperProtected is { } tamper ? OnOff(tamper) : "未知")}");
        await output.WriteLineAsync($"引擎版本：{status.EngineVersion ?? "未知"}");
        await output.WriteLineAsync($"病毒库版本：{status.SignatureVersion ?? "未知"}（更新于 {Time(status.SignatureLastUpdated)}）");
        await output.WriteLineAsync($"上次快速扫描：{Time(status.QuickScanEndTime)}");
        await output.WriteLineAsync($"上次全盘扫描：{Time(status.FullScanEndTime)}");
        if (status.CurrentScan is { } scan)
        {
            await output.WriteLineAsync($"正在进行：{OperationName(scan.Operation)}（开始于 {Time(scan.StartedAt)}）");
        }

        if (status.CurrentUpdate is { } update)
        {
            await output.WriteLineAsync($"正在进行：{OperationName(update.Operation)}（开始于 {Time(update.StartedAt)}）");
        }
    }

    private static string OnOff(bool value) => value ? "开启" : "关闭";

    private static string Time(DateTimeOffset? value) =>
        value is { } time ? time.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) : "无记录";

    private static string OperationName(DefenderOperationKind operation) => operation switch
    {
        DefenderOperationKind.QuickScan => "快速扫描",
        DefenderOperationKind.FullScan => "全盘扫描",
        DefenderOperationKind.CustomScan => "自定义扫描",
        DefenderOperationKind.SignatureUpdate => "更新病毒库",
        _ => operation.ToString(),
    };

    private static Option<bool> DevOption() => new("--dev") { Description = "连接开发环境的服务" };
}
