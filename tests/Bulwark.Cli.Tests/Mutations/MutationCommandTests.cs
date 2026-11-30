using Bulwark.Cli.Mutations;
using Bulwark.Cli.Tests.Admin;
using Bulwark.Contracts;
using Bulwark.Ipc;

using NSubstitute;

namespace Bulwark.Cli.Tests.Mutations;

public sealed class MutationCommandTests : IDisposable
{
    private readonly AdminHarness _harness = new();

    private static CancellationToken Ct => AdminHarness.Ct;

    public void Dispose() => _harness.Dispose();

    [Theory]
    [InlineData(MutationDispositionValue.Applied, ExitCodes.Success)]
    [InlineData(MutationDispositionValue.Failed, ExitCodes.PartialSuccess)]
    [InlineData(MutationDispositionValue.Simulated, ExitCodes.GeneralError)]
    [InlineData(MutationDispositionValue.Skipped, ExitCodes.GeneralError)]
    public async Task Revert_ResultDisposition_IsMappedToExitCode(MutationDispositionValue disposition, int expected)
    {
        _harness.Admin.RevertMutationAsync(Arg.Any<RevertMutationRequest>(), Arg.Any<CancellationToken>())
            .Returns(new MutationResult { Disposition = disposition, MutationId = 43, Message = "执行失败（关联 ID：abcd）" });

        var exitCode = await MutationCommand.RevertAsync("42", _harness.Context, Ct);

        Assert.Equal(expected, exitCode);
        await _harness.Admin.Received(1).RevertMutationAsync(new RevertMutationRequest { MutationId = 42 }, Arg.Any<CancellationToken>());
        await _harness.Connections.Received(1).ConnectAsync(PipeChannel.Admin, true, Arg.Any<CancellationToken>());
        Assert.False(string.IsNullOrWhiteSpace(_harness.Output.ToString()));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("+1")]
    [InlineData(" 1")]
    [InlineData("1.5")]
    [InlineData("abc")]
    [InlineData("")]
    [InlineData("99999999999999999999")]
    public async Task Revert_InvalidId_Returns2WithoutConnecting(string id)
    {
        var exitCode = await MutationCommand.RevertAsync(id, _harness.Context, Ct);

        Assert.Equal(ExitCodes.UsageError, exitCode);
        Assert.Equal(MutationCommand.InvalidIdText, _harness.Error.ToString().Trim());
        Assert.Empty(_harness.Connections.ReceivedCalls());
    }

    [Fact]
    public async Task List_PrintsItemsAndMarksRevertible()
    {
        _harness.User.QueryMutationsAsync(Arg.Any<MutationQueryRequest>(), Arg.Any<CancellationToken>()).Returns(new MutationPage
        {
            Items =
            [
                new MutationInfo
                {
                    Id = 7,
                    Feature = "autostart.guard",
                    Kind = MutationKindValue.Intercept,
                    Subject = "HKCU Run: Foo",
                    Description = "删除自启动项 Foo",
                    Status = MutationStatusValue.Applied,
                    Revertible = true,
                    CreatedAt = new DateTimeOffset(2026, 11, 30, 4, 0, 0, TimeSpan.Zero),
                },
            ],
            NextBeforeId = null,
        });

        var exitCode = await MutationCommand.ListAsync(asJson: false, _harness.Context, Ct);

        Assert.Equal(ExitCodes.Success, exitCode);
        var output = _harness.Output.ToString();
        Assert.StartsWith("#7  ", output, StringComparison.Ordinal);
        Assert.Contains("autostart.guard  已生效  删除自启动项 Foo（可撤销）", output, StringComparison.Ordinal);
    }
}
