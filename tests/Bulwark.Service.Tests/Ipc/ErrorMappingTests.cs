using Bulwark.Contracts;
using Bulwark.Ipc;
using Bulwark.Service.Ipc;

using Microsoft.Extensions.Logging;

using Nerdbank.Streams;

using StreamJsonRpc;

namespace Bulwark.Service.Tests.Ipc;

public sealed class ErrorMappingTests
{
    public interface IFailingApi
    {
        Task FailWithSecretAsync(CancellationToken cancellationToken);

        Task FailWithAccessDeniedAsync(CancellationToken cancellationToken);

        Task<string> LogInsideCallAsync(CancellationToken cancellationToken);
    }

    private sealed class FailingTarget(ILogger logger) : IFailingApi
    {
        public Task FailWithSecretAsync(CancellationToken cancellationToken) =>
            throw new InvalidOperationException("secret-detail");

        public Task FailWithAccessDeniedAsync(CancellationToken cancellationToken) =>
            throw RpcErrors.AccessDenied();

        public Task<string> LogInsideCallAsync(CancellationToken cancellationToken)
        {
            logger.Log(LogLevel.Information, default, "inside call", null, (state, _) => state);
            return Task.FromResult("done");
        }
    }

    private sealed class Harness : IAsyncDisposable
    {
        private readonly BulwarkJsonRpc server;
        private readonly BulwarkClientRpc client;

        public Harness(CapturingLoggerProvider logs)
        {
            var logger = logs.CreateLogger("test");
            var (serverStream, clientStream) = FullDuplexStream.CreatePair();
            server = new BulwarkJsonRpc(new HeaderDelimitedMessageHandler(serverStream, BulwarkJson.CreateFormatter()), logger, new RpcCallContext());
            server.AddLocalRpcTarget(new FailingTarget(logger));
            server.StartListening();
            client = new BulwarkClientRpc(new HeaderDelimitedMessageHandler(clientStream, BulwarkJson.CreateFormatter()));
            Api = ExceptionTranslatingProxy<IFailingApi>.Create(client.Attach<IFailingApi>());
            client.StartListening();
        }

        public IFailingApi Api { get; }

        public ValueTask DisposeAsync()
        {
            client.Dispose();
            server.Dispose();
            return ValueTask.CompletedTask;
        }
    }

    [Fact]
    public async Task InternalError_DoesNotLeakExceptionMessage()
    {
        var logs = new CapturingLoggerProvider();
        await using var harness = new Harness(logs);

        var ex = await Assert.ThrowsAsync<BulwarkRpcException>(() => harness.Api.FailWithSecretAsync(TestContext.Current.CancellationToken));

        Assert.Equal(RpcErrorCodes.InternalError, ex.Code);
        Assert.DoesNotContain("secret-detail", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("InvalidOperationException", ex.Message, StringComparison.Ordinal);
        Assert.False(string.IsNullOrEmpty(ex.CorrelationId));
        Assert.Contains(ex.CorrelationId, ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task InternalError_Always_LogsOriginalExceptionAsErrorWithSameCorrelationId()
    {
        var logs = new CapturingLoggerProvider();
        await using var harness = new Harness(logs);

        var ex = await Assert.ThrowsAsync<BulwarkRpcException>(() => harness.Api.FailWithSecretAsync(TestContext.Current.CancellationToken));

        var entry = Assert.Single(logs.Entries, e => e.Level == LogLevel.Error);
        Assert.IsType<InvalidOperationException>(entry.Exception);
        Assert.Contains(ex.CorrelationId!, entry.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AccessDenied_RpcErrors_ReachesClientAsAccessDeniedWithCorrelationId()
    {
        var logs = new CapturingLoggerProvider();
        await using var harness = new Harness(logs);

        var ex = await Assert.ThrowsAsync<BulwarkRpcException>(() => harness.Api.FailWithAccessDeniedAsync(TestContext.Current.CancellationToken));

        Assert.Equal(RpcErrorCodes.AccessDenied, ex.Code);
        Assert.False(string.IsNullOrEmpty(ex.CorrelationId));
    }

    [Fact]
    public async Task Call_Always_LogsInsideCorrelationIdScope()
    {
        var logs = new CapturingLoggerProvider();
        await using var harness = new Harness(logs);

        await harness.Api.LogInsideCallAsync(TestContext.Current.CancellationToken);

        var entry = Assert.Single(logs.Entries, e => e.Message == "inside call");
        var correlation = Assert.Single(entry.Scope, p => p.Key == "CorrelationId");
        Assert.False(string.IsNullOrEmpty(correlation.Value as string));
    }
}
