using System.IO.Pipes;
using System.Security.Principal;

using Bulwark.Contracts;

using StreamJsonRpc;

namespace Bulwark.Ipc;

public static class BulwarkClient
{
    public static async Task<IBulwarkConnection> ConnectAsync(BulwarkClientOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);

        var pipeName = PipeNames.Get(options.Channel, options.Development, options.PipeNameSuffixOverride);

        // Identification：服务端只能查看身份，不能冒充客户端（ADR-0003 §3）
        var pipe = new NamedPipeClientStream(
            ".",
            pipeName,
            PipeDirection.InOut,
            PipeOptions.Asynchronous,
            TokenImpersonationLevel.Identification);
        try
        {
            await ConnectPipeAsync(pipe, options.ConnectTimeout, cancellationToken).ConfigureAwait(false);

            // Development 同时决定管道名和是否校验，二者不能分开配置；Production 没有任何跳过校验的途径
            if (!options.Development)
            {
                ServerIdentityVerifier.Verify(pipe.SafePipeHandle);
            }

            return CreateConnection(pipe, options.Channel, options.Callbacks);
        }
        catch
        {
            await pipe.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private static async Task ConnectPipeAsync(NamedPipeClientStream pipe, TimeSpan timeout, CancellationToken cancellationToken)
    {
        try
        {
            await pipe.ConnectAsync(checked((int)timeout.TotalMilliseconds), cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException ex)
        {
            throw new BulwarkRpcException(RpcErrorCodes.ServiceUnavailable, "无法连接壁垒服务，请确认服务正在运行。", innerException: ex);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new BulwarkRpcException(RpcErrorCodes.AccessDenied, "拒绝访问：没有权限连接该通道。", innerException: ex);
        }
        catch (IOException ex)
        {
            throw new BulwarkRpcException(RpcErrorCodes.ServiceUnavailable, "无法连接壁垒服务，请确认服务正在运行。", innerException: ex);
        }
    }

    private static BulwarkConnection CreateConnection(NamedPipeClientStream pipe, PipeChannel channel, IClientCallbacks? callbacks)
    {
        var rpc = new BulwarkClientRpc(new HeaderDelimitedMessageHandler(pipe, BulwarkJson.CreateFormatter()));
        try
        {
            var user = ExceptionTranslatingProxy<IUserApi>.Create(rpc.Attach<IUserApi>(new JsonRpcProxyOptions
            {
                MethodNameTransform = RpcMethodNames.Transform(RpcMethodNames.UserPrefix),
            }));
            var admin = channel == PipeChannel.Admin
                ? ExceptionTranslatingProxy<IAdminApi>.Create(rpc.Attach<IAdminApi>(new JsonRpcProxyOptions
                {
                    MethodNameTransform = RpcMethodNames.Transform(RpcMethodNames.AdminPrefix),
                }))
                : null;

            // 与服务端相同：按接口注册，只暴露接口成员（ADR-0003 §4、ADR-0009 §4）
            if (callbacks is not null)
            {
                rpc.AddLocalRpcTarget(typeof(IClientCallbacks), callbacks, new JsonRpcTargetOptions
                {
                    MethodNameTransform = RpcMethodNames.Transform(RpcMethodNames.ClientPrefix),
                });
            }

            rpc.StartListening();
            return new BulwarkConnection(rpc, pipe, user, admin);
        }
        catch
        {
            rpc.Dispose();
            throw;
        }
    }
}
