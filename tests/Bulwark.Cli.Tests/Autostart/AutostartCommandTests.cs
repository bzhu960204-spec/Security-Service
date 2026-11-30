using System.Text.Json;

using Bulwark.Cli.Autostart;
using Bulwark.Contracts;
using Bulwark.Ipc;

using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Bulwark.Cli.Tests.Autostart;

public sealed class AutostartCommandTests
{
    private readonly IAutostartClient _client = Substitute.For<IAutostartClient>();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static AutostartEntryInfo Entry(
        AutostartKindValue kind,
        string name,
        SignatureStatusValue status,
        string? publisher,
        bool isMicrosoft,
        string command) => new()
        {
            Key = $"{kind}|{name}".ToLowerInvariant(),
            Kind = kind,
            Scope = AutostartScopeValue.Machine,
            Location = kind == AutostartKindValue.Service ? $@"HKLM\SYSTEM\CurrentControlSet\Services\{name}" : @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Run",
            Name = name,
            Command = command,
            ImagePath = status == SignatureStatusValue.Unknown ? null : command,
            Enabled = true,
            SignatureStatus = status,
            Publisher = publisher,
            IsMicrosoft = isMicrosoft,
        };

    private static AutostartListInfo List() => new()
    {
        CollectedAt = new DateTimeOffset(2026, 11, 30, 4, 0, 0, TimeSpan.Zero),
        Entries =
        [
            Entry(AutostartKindValue.RegistryRun, "SecurityHealth", SignatureStatusValue.Signed, "Microsoft Windows", true, @"C:\Windows\System32\SecurityHealthSystray.exe"),
            Entry(AutostartKindValue.RegistryRun, "Contoso", SignatureStatusValue.Signed, "Contoso Ltd.", false, @"C:\Program Files\Contoso\tray.exe"),
            Entry(AutostartKindValue.Service, "evil", SignatureStatusValue.Unsigned, null, false, @"C:\Temp\evil.exe"),
            Entry(AutostartKindValue.Service, "gone", SignatureStatusValue.FileNotFound, null, false, @"C:\Gone\gone.exe"),
        ],
        Errors =
        [
            new AutostartSourceErrorInfo { Kind = AutostartKindValue.RegistryRun, UserName = @"PC\bob", Reason = "无法读取该用户的注册表" },
            new AutostartSourceErrorInfo { Kind = AutostartKindValue.ScheduledTask, Reason = "部分计划任务无法读取" },
        ],
    };

    private async Task<(int ExitCode, string Output, string Error)> RunAsync(bool json = false, AutostartKindValue? kind = null, bool unsignedOnly = false)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var exitCode = await AutostartCommand.RunListAsync(
            new AutostartCommand.ListOptions(json, kind, unsignedOnly, Development: true), _client, output, error, Ct);
        return (exitCode, output.ToString(), error.ToString());
    }

    [Fact]
    public async Task List_Text_OneLinePerEntryInFixedColumnOrderThenErrors()
    {
        _client.GetEntriesAsync(true, Arg.Any<CancellationToken>()).Returns(List());

        var (exitCode, output, _) = await RunAsync();

        Assert.Equal(ExitCodes.Success, exitCode);
        var lines = output.Split(Environment.NewLine);
        Assert.StartsWith("共 4 项（采集时间 ", lines[0], StringComparison.Ordinal);
        Assert.Equal(
            @"注册表 Run | HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Run | SecurityHealth | 微软签名（Microsoft Windows） | C:\Windows\System32\SecurityHealthSystray.exe",
            lines[1]);
        Assert.Equal(
            @"注册表 Run | HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Run | Contoso | 已签名（Contoso Ltd.） | C:\Program Files\Contoso\tray.exe",
            lines[2]);
        Assert.Equal(@"服务 | HKLM\SYSTEM\CurrentControlSet\Services\evil | evil | 未签名 | C:\Temp\evil.exe", lines[3]);
        Assert.Equal(@"服务 | HKLM\SYSTEM\CurrentControlSet\Services\gone | gone | 文件不存在 | C:\Gone\gone.exe", lines[4]);
        Assert.Contains("以下位置无法读取：", lines);
        Assert.Contains(@"  注册表 Run（PC\bob）：无法读取该用户的注册表", lines);
        Assert.Contains("  计划任务：部分计划任务无法读取", lines);
    }

    [Fact]
    public async Task List_Unsigned_HidesMicrosoftSignedEntries()
    {
        _client.GetEntriesAsync(true, Arg.Any<CancellationToken>()).Returns(List());

        var (_, output, _) = await RunAsync(unsignedOnly: true);

        Assert.DoesNotContain("SecurityHealth", output, StringComparison.Ordinal);
        Assert.Contains("| Contoso |", output, StringComparison.Ordinal);
        Assert.Contains("| evil |", output, StringComparison.Ordinal);
        Assert.StartsWith("共 3 项", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task List_Kind_FiltersEntriesAndErrors()
    {
        _client.GetEntriesAsync(true, Arg.Any<CancellationToken>()).Returns(List());

        var (_, output, _) = await RunAsync(kind: AutostartKindValue.Service);

        var lines = output.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(3, lines.Length);
        Assert.All(lines.Skip(1), l => Assert.StartsWith("服务 | ", l, StringComparison.Ordinal));
        Assert.DoesNotContain("以下位置无法读取", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task List_JsonWithFilters_IsDeserializableAndFiltered()
    {
        _client.GetEntriesAsync(true, Arg.Any<CancellationToken>()).Returns(List());

        var (exitCode, output, _) = await RunAsync(json: true, kind: AutostartKindValue.RegistryRun, unsignedOnly: true);

        Assert.Equal(ExitCodes.Success, exitCode);
        var list = JsonSerializer.Deserialize<AutostartListInfo>(output, BulwarkJson.Options);
        Assert.NotNull(list);
        var entry = Assert.Single(list.Entries);
        Assert.Equal("Contoso", entry.Name);
        Assert.Equal(AutostartKindValue.RegistryRun, Assert.Single(list.Errors).Kind);
        Assert.Contains("\"kind\":\"RegistryRun\"", output, StringComparison.Ordinal);
    }

    [Fact]
    public void Create_KindOption_ParsesEnumName()
    {
        var command = AutostartCommand.Create(() => _client);

        var parse = command.Parse(["list", "--kind", "ScheduledTask", "--unsigned", "--dev"]);

        Assert.Empty(parse.Errors);
        Assert.Equal(AutostartKindValue.ScheduledTask, parse.GetValue<AutostartKindValue?>("--kind"));
        Assert.True(parse.GetValue<bool>("--unsigned"));
    }

    [Fact]
    public void Create_UnknownKind_IsParseError()
    {
        var command = AutostartCommand.Create(() => _client);

        Assert.NotEmpty(command.Parse(["list", "--kind", "Nope"]).Errors);
    }

    [Theory]
    [InlineData(RpcErrorCodes.ServiceUnavailable, ExitCodes.ServiceUnavailable)]
    [InlineData(RpcErrorCodes.AccessDenied, ExitCodes.AccessDenied)]
    [InlineData(RpcErrorCodes.InternalError, ExitCodes.GeneralError)]
    public async Task List_RpcError_MapsExitCodeAndWritesError(int code, int expectedExitCode)
    {
        _client.GetEntriesAsync(true, Arg.Any<CancellationToken>()).ThrowsAsync(new BulwarkRpcException(code, "服务内部错误"));

        var (exitCode, output, error) = await RunAsync();

        Assert.Equal(expectedExitCode, exitCode);
        Assert.Empty(output);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }
}
