using System.Text.Json;

using Bulwark.Cli.Boot;
using Bulwark.Contracts;
using Bulwark.Ipc;

using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Bulwark.Cli.Tests.Boot;

public sealed class BootCommandTests
{
    private readonly IBootClient _client = Substitute.For<IBootClient>();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static BootRecordInfo Boot(int day, long bootTimeMs, params BootDegradationInfo[] degradations) => new()
    {
        BootStartedAt = new DateTimeOffset(2026, 11, day, 0, 0, 0, TimeSpan.Zero),
        BootTimeMs = bootTimeMs,
        MainPathBootTimeMs = 20000,
        PostBootTimeMs = 5000,
        Degradations = degradations,
    };

    private static BootPerformanceInfo Info(params BootRecordInfo[] boots) => new() { Available = true, Boots = boots };

    private async Task<(int ExitCode, string Output, string Error)> RunAsync(int count = 10, bool json = false)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var exitCode = await BootCommand.RunAsync(count, json, development: true, _client, output, error, Ct);
        return (exitCode, output.ToString(), error.ToString());
    }

    [Fact]
    public async Task Run_Text_ListsBootsAndLatestDegradations()
    {
        _client.GetAsync(3, true, Arg.Any<CancellationToken>()).Returns(Info(
            Boot(30, 35200, new BootDegradationInfo
            {
                Kind = BootDegradationKindValue.Driver,
                Name = "slow.sys",
                FriendlyName = "慢驱动",
                TotalTimeMs = 4000,
                DegradationTimeMs = 3000,
            }),
            Boot(29, 25000)));

        var (exitCode, output, _) = await RunAsync(count: 3);

        Assert.Equal(ExitCodes.Success, exitCode);
        var lines = output.Split(Environment.NewLine);
        Assert.Equal("最近 2 次开机：", lines[0]);
        Assert.Contains("总耗时 35.2 秒（主路径 20.0 秒，开机后 5.0 秒）", lines[1], StringComparison.Ordinal);
        Assert.Contains("  [驱动] 慢驱动（slow.sys）：拖慢 3.0 秒", lines);
    }

    [Fact]
    public async Task Run_LatestWithoutDegradations_PrintsHint()
    {
        _client.GetAsync(10, true, Arg.Any<CancellationToken>()).Returns(Info(Boot(30, 30000)));

        var (_, output, _) = await RunAsync();

        Assert.Contains(BootCommand.NoDegradationsText, output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_Unavailable_WritesReasonAndFails()
    {
        _client.GetAsync(10, true, Arg.Any<CancellationToken>())
            .Returns(new BootPerformanceInfo { Available = false, UnavailableReason = "需要管理员权限", Boots = [] });

        var (exitCode, output, error) = await RunAsync();

        Assert.Equal(ExitCodes.GeneralError, exitCode);
        Assert.Empty(output);
        Assert.Equal("无法读取开机性能日志：需要管理员权限", error.Trim());
    }

    [Fact]
    public async Task Run_Json_IsDeserializable()
    {
        _client.GetAsync(10, true, Arg.Any<CancellationToken>()).Returns(Info(Boot(30, 30000)));

        var (exitCode, output, _) = await RunAsync(json: true);

        Assert.Equal(ExitCodes.Success, exitCode);
        var info = JsonSerializer.Deserialize<BootPerformanceInfo>(output, BulwarkJson.Options);
        Assert.NotNull(info);
        Assert.True(info.Available);
        Assert.Equal(30000, Assert.Single(info.Boots).BootTimeMs);
    }

    [Theory]
    [InlineData(RpcErrorCodes.ServiceUnavailable, ExitCodes.ServiceUnavailable)]
    [InlineData(RpcErrorCodes.InvalidArgument, ExitCodes.GeneralError)]
    public async Task Run_RpcError_MapsExitCode(int code, int expectedExitCode)
    {
        _client.GetAsync(Arg.Any<int>(), true, Arg.Any<CancellationToken>()).ThrowsAsync(new BulwarkRpcException(code, "开机次数必须在 1 到 30 之间。"));

        var (exitCode, output, error) = await RunAsync(count: 31);

        Assert.Equal(expectedExitCode, exitCode);
        Assert.Empty(output);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }
}
