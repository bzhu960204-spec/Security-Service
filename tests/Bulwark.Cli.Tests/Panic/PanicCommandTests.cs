using System.Text.Json;

using Bulwark.Cli.Panic;
using Bulwark.Contracts;
using Bulwark.Core.Safety;
using Bulwark.Ipc;
using Bulwark.Platform.Windows.Security;
using Bulwark.Testing;

using Microsoft.Extensions.Logging.Abstractions;

using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Bulwark.Cli.Tests.Panic;

public sealed class PanicCommandTests : IDisposable
{
    private readonly TempDirectory _config = TempDirectory.Create();
    private readonly IElevationInfo _elevation = Substitute.For<IElevationInfo>();
    private readonly IPanicFlagStore _flag = Substitute.For<IPanicFlagStore>();
    private readonly IDataRootProvisioner _dataRoot = Substitute.For<IDataRootProvisioner>();
    private readonly IAdminPanicClient _client = Substitute.For<IAdminPanicClient>();
    private readonly StringWriter _output = new();
    private readonly StringWriter _error = new();

    public PanicCommandTests()
    {
        _elevation.IsElevated.Returns(true);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _output.Dispose();
        _error.Dispose();
        _config.Dispose();
    }

    [Fact]
    public async Task Panic_NotElevated_ReturnsAccessDeniedWithoutWritingFlag()
    {
        _elevation.IsElevated.Returns(false);

        var exitCode = await RunAsync();

        Assert.Equal(ExitCodes.AccessDenied, exitCode);
        _flag.DidNotReceive().Write(Arg.Any<string?>(), Arg.Any<DateTimeOffset>());
        await _client.DidNotReceive().PanicAsync(Arg.Any<string?>(), Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Panic_ServiceUnavailable_WritesFlagAndReturnsSuccess()
    {
        _client.PanicAsync(Arg.Any<string?>(), Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new BulwarkRpcException(RpcErrorCodes.ServiceUnavailable, "unavailable"));

        var exitCode = await RunAsync("原因");

        Assert.Equal(ExitCodes.Success, exitCode);
        _flag.Received(1).Write("原因", Arg.Any<DateTimeOffset>());
        Assert.Contains("服务未运行", _output.ToString(), StringComparison.Ordinal);
        Assert.Contains("panic --clear", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Panic_FlagWrittenBeforeCallingService()
    {
        var order = new List<string>();
        _flag.When(f => f.Write(Arg.Any<string?>(), Arg.Any<DateTimeOffset>())).Do(_ => order.Add("flag"));
        _client.PanicAsync(Arg.Any<string?>(), Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                order.Add("service");
                return Result(0);
            });

        await RunAsync();

        Assert.Equal(["flag", "service"], order);
    }

    [Fact]
    public async Task Panic_SomeRevertsFailed_ReturnsPartialSuccessAndListsFailures()
    {
        _client.PanicAsync(Arg.Any<string?>(), Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>()).Returns(Result(1));

        var exitCode = await RunAsync();

        Assert.Equal(ExitCodes.PartialSuccess, exitCode);
        Assert.Contains("失败：撤销：坏的", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Panic_AllReverted_ReturnsSuccessAndUsesTenMinuteTimeout()
    {
        _client.PanicAsync(Arg.Any<string?>(), Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>()).Returns(Result(0));

        var exitCode = await RunAsync();

        Assert.Equal(ExitCodes.Success, exitCode);
        await _client.Received(1).PanicAsync(null, TimeSpan.FromMinutes(10), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Panic_CallTimesOut_ReturnsPartialSuccessWithHint()
    {
        _client.PanicAsync(Arg.Any<string?>(), Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>()).ThrowsAsync(new TimeoutException());

        var exitCode = await RunAsync();

        Assert.Equal(ExitCodes.PartialSuccess, exitCode);
        Assert.Contains("撤销仍在后台进行", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Panic_ReasonTooLong_UsageError()
    {
        var exitCode = await RunAsync(new string('x', PanicRequest.MaxReasonLength + 1));

        Assert.Equal(ExitCodes.UsageError, exitCode);
        _flag.DidNotReceive().Write(Arg.Any<string?>(), Arg.Any<DateTimeOffset>());
    }

    [Fact]
    public async Task Panic_ConfigDirectoryMissing_ProvisionsDataRootFirst()
    {
        _client.PanicAsync(Arg.Any<string?>(), Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>()).Returns(Result(0));

        await PanicCommand.RunAsync(null, false, Context(Path.Combine(_config.Path, "missing")), _output, _error, Ct);

        await _dataRoot.Received(1).ProvisionAsync(_config.Path, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Panic_DataRootUntrusted_FlagNotWrittenButServiceStillCalled()
    {
        // T0.11 R2：数据目录不受信任时 install 拒绝接管，panic 也不能因此中止
        _dataRoot.ProvisionAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new UntrustedDataRootException("untrusted"));
        _client.PanicAsync(Arg.Any<string?>(), Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>()).Returns(Result(0));

        var exitCode = await PanicCommand.RunAsync(null, false, Context(Path.Combine(_config.Path, "missing")), _output, _error, Ct);

        Assert.Equal(ExitCodes.Success, exitCode);
        _flag.DidNotReceive().Write(Arg.Any<string?>(), Arg.Any<DateTimeOffset>());
        await _client.Received(1).PanicAsync(Arg.Any<string?>(), Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>());
        Assert.Contains("标记写入失败", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Panic_Json_IsDeserializable()
    {
        _client.PanicAsync(Arg.Any<string?>(), Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>()).Returns(Result(1));

        await PanicCommand.RunAsync(null, true, Context(_config.Path), _output, _error, Ct);

        using var json = JsonDocument.Parse(_output.ToString());
        Assert.True(json.RootElement.GetProperty("flagWritten").GetBoolean());
        Assert.Equal(1, json.RootElement.GetProperty("result").GetProperty("failedCount").GetInt32());
    }

    [Fact]
    public async Task Clear_Elevated_ClearsFlag()
    {
        var exitCode = await PanicCommand.ClearAsync(Context(_config.Path), _output, _error, Ct);

        Assert.Equal(ExitCodes.Success, exitCode);
        _flag.Received(1).Clear();
        Assert.Contains("重启", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Clear_NotElevated_ReturnsAccessDenied()
    {
        _elevation.IsElevated.Returns(false);

        var exitCode = await PanicCommand.ClearAsync(Context(_config.Path), _output, _error, Ct);

        Assert.Equal(ExitCodes.AccessDenied, exitCode);
        _flag.DidNotReceive().Clear();
    }

    private Task<int> RunAsync(string? reason = null) =>
        PanicCommand.RunAsync(reason, false, Context(_config.Path), _output, _error, Ct);

    private PanicContext Context(string machineConfigDirectory) => new()
    {
        Elevation = _elevation,
        Flag = _flag,
        DataRoot = _dataRoot,
        Client = _client,
        DataRootPath = _config.Path,
        MachineConfigDirectory = machineConfigDirectory,
        TimeProvider = TimeProvider.System,
        Logger = NullLogger.Instance,
    };

    private static PanicResult Result(int failed) => new()
    {
        RevertedCount = 2,
        FailedCount = failed,
        Items = failed == 0
            ? [new PanicItemResult { Description = "撤销：好的", Succeeded = true }]
            : [new PanicItemResult { Description = "撤销：坏的", Succeeded = false, Error = "x" }],
    };
}
