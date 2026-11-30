using System.CommandLine;
using System.Globalization;
using System.Text.Json;

using Bulwark.Cli.Admin;
using Bulwark.Contracts;
using Bulwark.Ipc;

namespace Bulwark.Cli.Mutations;

/// <summary>
/// bulwark-cli mutation list [--json] [--dev]（用户管道，不需要提权）、
/// mutation revert &lt;id&gt; [--dev]（需要提权）：Applied → 0，Failed → 5，其他 → 1。
/// </summary>
internal static class MutationCommand
{
    internal const string InvalidIdText = "改动 ID 必须是正整数。";
    internal const string EmptyText = "没有改动记录。";

    public static Command Create(Func<bool, AdminCommandContext> createContext)
    {
        var json = new Option<bool>("--json") { Description = "以 JSON 输出" };
        var listDev = DevOption();
        var list = new Command("list", "列出壁垒做过的系统改动（最近 50 条）") { json, listDev };
        list.SetAction((parseResult, cancellationToken) =>
            ListAsync(parseResult.GetValue(json), createContext(parseResult.GetValue(listDev)), cancellationToken));

        var id = new Argument<string>("id") { Description = "改动记录的 ID" };
        var revertDev = DevOption();
        var revert = new Command("revert", "撤销一条改动（需要管理员权限）") { id, revertDev };
        revert.SetAction((parseResult, cancellationToken) => RevertAsync(
            parseResult.GetValue(id) ?? string.Empty,
            createContext(parseResult.GetValue(revertDev)),
            cancellationToken));

        return new Command("mutation", "壁垒做过的系统改动") { list, revert };
    }

    internal static Task<int> ListAsync(bool asJson, AdminCommandContext context, CancellationToken cancellationToken) =>
        AdminCommandRunner.RunUserAsync(
            context,
            async (user, token) =>
            {
                var page = await user.QueryMutationsAsync(new MutationQueryRequest(), token);
                if (asJson)
                {
                    await context.Output.WriteLineAsync(JsonSerializer.Serialize(page, BulwarkJson.Options));
                    return ExitCodes.Success;
                }

                if (page.Items.Count == 0)
                {
                    await context.Output.WriteLineAsync(EmptyText);
                    return ExitCodes.Success;
                }

                foreach (var item in page.Items)
                {
                    await context.Output.WriteLineAsync(string.Create(
                        CultureInfo.InvariantCulture,
                        $"#{item.Id}  {item.CreatedAt.ToLocalTime():yyyy-MM-dd HH:mm:ss}  {item.Feature}  {StatusText(item.Status)}  {item.Description}{(item.Revertible ? "（可撤销）" : string.Empty)}"));
                }

                if (page.NextBeforeId is not null)
                {
                    await context.Output.WriteLineAsync("（只显示最近的记录）");
                }

                return ExitCodes.Success;
            },
            cancellationToken);

    internal static async Task<int> RevertAsync(string id, AdminCommandContext context, CancellationToken cancellationToken)
    {
        if (!long.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var mutationId) || mutationId < 1)
        {
            await context.Error.WriteLineAsync(InvalidIdText);
            return ExitCodes.UsageError;
        }

        return await AdminCommandRunner.RunAsync(
            context,
            async (admin, token) =>
            {
                var result = await admin.RevertMutationAsync(new RevertMutationRequest { MutationId = mutationId }, token);
                return await ReportAsync(mutationId, result, context);
            },
            cancellationToken);
    }

    internal static int MapDisposition(MutationDispositionValue disposition) => disposition switch
    {
        MutationDispositionValue.Applied => ExitCodes.Success,
        MutationDispositionValue.Failed => ExitCodes.PartialSuccess,
        _ => ExitCodes.GeneralError,
    };

    private static async Task<int> ReportAsync(long mutationId, MutationResult result, AdminCommandContext context)
    {
        var detail = result.Message is { Length: > 0 } message ? $"：{message}" : "。";
        var text = result.Disposition switch
        {
            MutationDispositionValue.Applied => string.Create(CultureInfo.InvariantCulture, $"已撤销改动 #{mutationId}。"),
            MutationDispositionValue.Failed => "撤销失败" + detail,
            MutationDispositionValue.Simulated => "只记录了撤销操作，没有实际执行" + detail,
            _ => "未执行撤销" + detail,
        };
        await context.Output.WriteLineAsync(text);
        return MapDisposition(result.Disposition);
    }

    private static string StatusText(MutationStatusValue status) => status switch
    {
        MutationStatusValue.Pending => "进行中",
        MutationStatusValue.Applied => "已生效",
        MutationStatusValue.Failed => "失败",
        MutationStatusValue.Unknown => "状态未知",
        MutationStatusValue.Reverted => "已撤销",
        MutationStatusValue.RevertFailed => "撤销失败",
        _ => status.ToString(),
    };

    private static Option<bool> DevOption() => new("--dev") { Description = "连接开发环境的服务" };
}
