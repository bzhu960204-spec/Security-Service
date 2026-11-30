using System.CommandLine;
using System.Globalization;
using System.Text.Json;

using Bulwark.Contracts;
using Bulwark.Ipc;

namespace Bulwark.Cli.Compliance;

/// <summary>bulwark-cli compliance status [--json] [--dev] [--run]：显示最新的合规报告（不需要提权）。命令成功即返回 0。</summary>
internal static class ComplianceCommand
{
    internal const string NoReportText = "尚未运行过合规检查。使用 --run 立即检查。";

    public static Command Create(Func<IComplianceClient> createClient)
    {
        var json = new Option<bool>("--json") { Description = "以 JSON 输出" };
        var dev = new Option<bool>("--dev") { Description = "连接开发环境的服务" };
        var run = new Option<bool>("--run") { Description = "先立即运行一次检查（30 秒内只能运行一次）" };
        var status = new Command("status", "显示最新的合规检查结果") { json, dev, run };
        status.SetAction((parseResult, cancellationToken) => RunStatusAsync(
            parseResult.GetValue(json),
            parseResult.GetValue(dev),
            parseResult.GetValue(run),
            createClient(),
            Console.Out,
            Console.Error,
            cancellationToken));
        return new Command("compliance", "合规检查") { status };
    }

    internal static async Task<int> RunStatusAsync(
        bool asJson,
        bool development,
        bool runFirst,
        IComplianceClient client,
        TextWriter output,
        TextWriter error,
        CancellationToken cancellationToken)
    {
        ComplianceReportInfo? report;
        try
        {
            report = runFirst
                ? await client.RunAsync(development, cancellationToken)
                : await client.GetReportAsync(development, cancellationToken);
        }
        catch (BulwarkRpcException ex)
        {
            await error.WriteLineAsync(ex.Code switch
            {
                RpcErrorCodes.ServiceUnavailable => "无法连接壁垒服务。",
                RpcErrorCodes.RateLimited => "请求过于频繁：两次检查之间至少间隔 30 秒。",
                _ => ex.Message,
            });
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
            await output.WriteLineAsync(JsonSerializer.Serialize(report, BulwarkJson.Options));
        }
        else if (report is null)
        {
            await output.WriteLineAsync(NoReportText);
        }
        else
        {
            await WriteTextAsync(report, output);
        }

        return ExitCodes.Success;
    }

    internal static async Task WriteTextAsync(ComplianceReportInfo report, TextWriter output)
    {
        await output.WriteLineAsync(string.Create(
            CultureInfo.InvariantCulture,
            $"总体：{DescribeOverall(report.Overall)}（检查时间 {report.CollectedAt.ToLocalTime():yyyy-MM-dd HH:mm:ss}）"));

        foreach (var group in report.Checks.GroupBy(c => c.Category).OrderBy(g => g.Key))
        {
            await output.WriteLineAsync();
            await output.WriteLineAsync($"【{CategoryName(group.Key)}】");
            foreach (var check in group)
            {
                await output.WriteLineAsync($"  {Symbol(check.Status)} {check.Title}：{check.Detail}");
                if (check.Status is ComplianceStatusValue.Fail or ComplianceStatusValue.Warning
                    && check.Recommendation is { Length: > 0 } recommendation)
                {
                    await output.WriteLineAsync($"      建议：{recommendation}");
                }
            }
        }
    }

    internal static string Symbol(ComplianceStatusValue status) => status switch
    {
        ComplianceStatusValue.Pass => "✔",
        ComplianceStatusValue.Warning => "⚠",
        ComplianceStatusValue.Fail => "✘",
        ComplianceStatusValue.NotApplicable => "–",
        _ => "?",
    };

    private static string DescribeOverall(ComplianceStatusValue status) => status switch
    {
        ComplianceStatusValue.Pass => "达标",
        ComplianceStatusValue.Warning => "需注意",
        ComplianceStatusValue.Fail => "不达标",
        _ => "无法确定",
    };

    private static string CategoryName(ComplianceCategoryValue category) => category switch
    {
        ComplianceCategoryValue.Antivirus => "病毒防护",
        ComplianceCategoryValue.Firewall => "防火墙",
        ComplianceCategoryValue.Encryption => "磁盘加密",
        ComplianceCategoryValue.Updates => "系统更新",
        ComplianceCategoryValue.Accounts => "账户",
        ComplianceCategoryValue.BootSecurity => "启动安全",
        ComplianceCategoryValue.Hardening => "系统加固",
        _ => category.ToString(),
    };
}
