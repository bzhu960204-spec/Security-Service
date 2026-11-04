using Bulwark.Contracts;
using Bulwark.Ipc;

using NSubstitute;

namespace Bulwark.Desktop.Tests.Services;

/// <summary>可控的连接替身：测试通过 <see cref="Drop"/> 模拟服务端断开。</summary>
internal sealed class FakeConnection : IBulwarkConnection
{
    private readonly TaskCompletionSource _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public FakeConnection(int apiVersion = ApiInfo.Version)
    {
        UserApi = Substitute.For<IUserApi>();
        UserApi.GetServerInfoAsync(Arg.Any<CancellationToken>()).Returns(new ServerInfo
        {
            ProductVersion = "0.1.0",
            ApiVersion = apiVersion,
            Environment = "Test",
            StartedAtUtc = new DateTimeOffset(2026, 11, 4, 0, 0, 0, TimeSpan.Zero),
            UptimeSeconds = 1,
        });
    }

    public IUserApi UserApi { get; }

    public int DisposeCount { get; private set; }

    public IUserApi User => UserApi;

    public IAdminApi Admin => throw new InvalidOperationException("Desktop must not use the admin channel.");

    public Task Completion => _completion.Task;

    public void Drop() => _completion.TrySetResult();

    public ValueTask DisposeAsync()
    {
        DisposeCount++;
        return ValueTask.CompletedTask;
    }
}
