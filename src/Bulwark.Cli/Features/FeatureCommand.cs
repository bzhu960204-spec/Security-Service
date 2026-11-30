using System.CommandLine;
using System.Text.Json;

using Bulwark.Cli.Admin;
using Bulwark.Cli.Status;
using Bulwark.Contracts;
using Bulwark.Ipc;

namespace Bulwark.Cli.Features;

/// <summary>
/// bulwark-cli feature list [--json] [--dev]（用户管道，不需要提权）、
/// feature set-mode &lt;feature&gt; &lt;Disabled|Audit|Learn|Enforce&gt; [--dev]、feature restart &lt;feature&gt; [--dev]（需要提权，ADR-0009 §5.2）。
/// </summary>
internal static class FeatureCommand
{
    internal const string InvalidModeText = "模式必须是 Disabled、Audit、Learn、Enforce 之一。";
    internal const string UnknownCeilingText = "未知";

    public static Command Create(Func<bool, AdminCommandContext> createContext)
    {
        var json = new Option<bool>("--json") { Description = "以 JSON 输出" };
        var listDev = DevOption();
        var list = new Command("list", "列出功能及其模式与运行状态") { json, listDev };
        list.SetAction((parseResult, cancellationToken) =>
            ListAsync(parseResult.GetValue(json), createContext(parseResult.GetValue(listDev)), cancellationToken));

        var setModeFeature = FeatureArgument();
        var mode = new Argument<string>("mode") { Description = "Disabled、Audit、Learn 或 Enforce" };
        var setModeDev = DevOption();
        var setMode = new Command("set-mode", "修改功能的配置模式（需要管理员权限）") { setModeFeature, mode, setModeDev };
        setMode.SetAction((parseResult, cancellationToken) => SetModeAsync(
            parseResult.GetValue(setModeFeature) ?? string.Empty,
            parseResult.GetValue(mode) ?? string.Empty,
            createContext(parseResult.GetValue(setModeDev)),
            cancellationToken));

        var restartFeature = FeatureArgument();
        var restartDev = DevOption();
        var restart = new Command("restart", "清零连续失败计数并重新启动功能（需要管理员权限）") { restartFeature, restartDev };
        restart.SetAction((parseResult, cancellationToken) => RestartAsync(
            parseResult.GetValue(restartFeature) ?? string.Empty,
            createContext(parseResult.GetValue(restartDev)),
            cancellationToken));

        return new Command("feature", "功能模式与运行状态") { list, setMode, restart };
    }

    internal static Task<int> ListAsync(bool asJson, AdminCommandContext context, CancellationToken cancellationToken) =>
        AdminCommandRunner.RunUserAsync(
            context,
            async (user, token) =>
            {
                var features = await user.GetFeaturesAsync(token);
                if (asJson)
                {
                    await context.Output.WriteLineAsync(JsonSerializer.Serialize(features, BulwarkJson.Options));
                    return ExitCodes.Success;
                }

                foreach (var feature in features)
                {
                    await context.Output.WriteLineAsync(
                        $"{feature.Id}（{feature.DisplayName}）：配置 {ModeText(feature.ConfiguredMode)}，有效 {ModeText(feature.EffectiveMode)}，{StateText(feature.State)}");
                    if (feature.LastError is { Length: > 0 } lastError)
                    {
                        await context.Output.WriteLineAsync($"    最近错误：{lastError}");
                    }
                }

                return ExitCodes.Success;
            },
            cancellationToken);

    internal static async Task<int> SetModeAsync(string feature, string mode, AdminCommandContext context, CancellationToken cancellationToken)
    {
        if (!TryParseMode(mode, out var parsed))
        {
            await context.Error.WriteLineAsync(InvalidModeText);
            return ExitCodes.UsageError;
        }

        var exitCode = await AdminCommandRunner.RunAsync(
            context,
            async (admin, token) =>
            {
                await admin.SetFeatureModeAsync(new SetFeatureModeRequest { Feature = feature, Mode = parsed }, token);
                await context.Output.WriteLineAsync($"已将功能 {feature} 的配置模式设为 {ModeText(parsed)}。");
                return ExitCodes.Success;
            },
            cancellationToken);

        // ADR-0009 §1.3：设为 Enforce 不会提高安全上限
        if (exitCode == ExitCodes.Success && parsed == FeatureMode.Enforce)
        {
            var ceiling = await TryReadCeilingAsync(context, cancellationToken);
            await context.Output.WriteLineAsync($"有效模式仍受安全上限限制；当前上限：{ceiling}");
        }

        return exitCode;
    }

    internal static Task<int> RestartAsync(string feature, AdminCommandContext context, CancellationToken cancellationToken) =>
        AdminCommandRunner.RunAsync(
            context,
            async (admin, token) =>
            {
                await admin.RestartFeatureAsync(new FeatureRequest { Feature = feature }, token);
                await context.Output.WriteLineAsync($"已重新启动功能 {feature}。");
                return ExitCodes.Success;
            },
            cancellationToken);

    /// <summary>只接受枚举名称（不区分大小写）；不接受数字。</summary>
    internal static bool TryParseMode(string value, out FeatureMode mode)
    {
        foreach (var candidate in Enum.GetValues<FeatureMode>())
        {
            if (string.Equals(candidate.ToString(), value, StringComparison.OrdinalIgnoreCase))
            {
                mode = candidate;
                return true;
            }
        }

        mode = default;
        return false;
    }

    internal static string ModeText(FeatureMode mode) => mode switch
    {
        FeatureMode.Disabled => "禁用",
        FeatureMode.Audit => "只记录",
        FeatureMode.Learn => "学习",
        FeatureMode.Enforce => "拦截",
        _ => mode.ToString(),
    };

    private static string StateText(FeatureState state) => state switch
    {
        FeatureState.Disabled => "未运行",
        FeatureState.Running => "运行中",
        FeatureState.Faulted => "故障",
        FeatureState.Stopping => "正在停止",
        _ => state.ToString(),
    };

    // 读取失败不影响 set-mode 的结果，只显示“未知”
    private static async Task<string> TryReadCeilingAsync(AdminCommandContext context, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(AdminCommandRunner.CallTimeout);
        try
        {
            await using var connection = await context.Connections.ConnectAsync(PipeChannel.User, context.Development, timeout.Token);
            var status = await connection.User.GetSafetyStatusAsync(timeout.Token);
            return SafetyText.Describe(status.Ceiling);
        }
        catch (Exception ex) when (ex is BulwarkRpcException or ServerIdentityException
            || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return UnknownCeilingText;
        }
    }

    private static Option<bool> DevOption() => new("--dev") { Description = "连接开发环境的服务" };

    private static Argument<string> FeatureArgument() => new("feature") { Description = "功能 ID，例如 autostart.guard" };
}
