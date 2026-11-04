using System.Reflection;
using System.Runtime.ExceptionServices;

using Bulwark.Contracts;

using StreamJsonRpc;

namespace Bulwark.Ipc;

/// <summary>包装 StreamJsonRpc 生成的代理，把远程错误和连接故障统一转换为 <see cref="BulwarkRpcException"/>（ADR-0006 §3）。</summary>
internal class ExceptionTranslatingProxy<T> : DispatchProxy
    where T : class
{
    private static readonly MethodInfo TranslateResultMethod =
        typeof(ExceptionTranslatingProxy<T>).GetMethod(nameof(TranslateResultAsync), BindingFlags.NonPublic | BindingFlags.Static)
        ?? throw new InvalidOperationException("TranslateResultAsync not found.");

    private T? inner;

    public static T Create(T inner)
    {
        var proxy = Create<T, ExceptionTranslatingProxy<T>>();
        ((ExceptionTranslatingProxy<T>)(object)proxy).inner = inner;
        return proxy;
    }

    internal static bool IsTranslatable(Exception exception) =>
        exception is RemoteRpcException or ConnectionLostException or ObjectDisposedException;

    internal static BulwarkRpcException Translate(Exception exception) => exception switch
    {
        RemoteRpcException remote => new BulwarkRpcException(
            remote.ErrorCode is { } code ? (int)code : RpcErrorCodes.InternalError,
            remote.Message,
            (remote.DeserializedErrorData as RpcErrorData)?.CorrelationId,
            remote),
        ConnectionLostException or ObjectDisposedException => new BulwarkRpcException(
            RpcErrorCodes.ServiceUnavailable,
            "与壁垒服务的连接已断开。",
            innerException: exception),
        _ => throw new ArgumentException("Exception cannot be translated.", nameof(exception)),
    };

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        ArgumentNullException.ThrowIfNull(targetMethod);
        var target = inner ?? throw new InvalidOperationException("Proxy is not initialized.");

        object? result;
        try
        {
            result = targetMethod.Invoke(target, args);
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            var original = ex.InnerException;
            ExceptionDispatchInfo.Capture(IsTranslatable(original) ? Translate(original) : original).Throw();
            throw;
        }

        return result switch
        {
            Task task when targetMethod.ReturnType == typeof(Task) => TranslateVoidAsync(task),
            Task task => TranslateResultMethod.MakeGenericMethod(targetMethod.ReturnType.GetGenericArguments()[0]).Invoke(null, [task]),
            _ => result,
        };
    }

    private static async Task TranslateVoidAsync(Task task)
    {
        try
        {
            await task.ConfigureAwait(false);
        }
        catch (Exception ex) when (IsTranslatable(ex))
        {
            throw Translate(ex);
        }
    }

    private static async Task<TResult> TranslateResultAsync<TResult>(Task<TResult> task)
    {
        try
        {
            return await task.ConfigureAwait(false);
        }
        catch (Exception ex) when (IsTranslatable(ex))
        {
            throw Translate(ex);
        }
    }
}
