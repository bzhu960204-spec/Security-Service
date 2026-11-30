using System.ComponentModel;
using System.Runtime.InteropServices;
using System.ServiceProcess;

using Microsoft.Win32;

using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Storage.FileSystem;
using Windows.Win32.System.Services;

namespace Bulwark.Platform.Windows.Services;

/// <summary>查询、启动、停止用 <see cref="ServiceController"/>；创建、删除、描述与失败恢复用 CsWin32。</summary>
public sealed class ServiceManager : IServiceManager
{
    private const int ErrorServiceDoesNotExist = 1060;
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(250);

    private readonly TimeProvider _timeProvider;

    public ServiceManager(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        _timeProvider = timeProvider;
    }

    public Task<ServiceDetails?> QueryAsync(string serviceName, CancellationToken cancellationToken)
    {
        ValidateServiceName(serviceName);
        cancellationToken.ThrowIfCancellationRequested();

        using var controller = new ServiceController(serviceName);
        try
        {
            var details = new ServiceDetails(
                controller.Status.ToString(),
                controller.StartType.ToString(),
                ReadImagePath(serviceName));
            return Task.FromResult<ServiceDetails?>(details);
        }
        catch (InvalidOperationException ex) when (ex.InnerException is Win32Exception { NativeErrorCode: ErrorServiceDoesNotExist })
        {
            return Task.FromResult<ServiceDetails?>(null);
        }
    }

    public Task CreateAsync(ServiceCreationSpec spec, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ValidateServiceName(spec.ServiceName);
        cancellationToken.ThrowIfCancellationRequested();

        var binaryPath = QuoteExecutablePath(spec.ExecutablePath);

        using var manager = OpenManager(PInvoke.SC_MANAGER_CREATE_SERVICE);
        // 设置失败恢复中的“重启”动作要求句柄带 SERVICE_START；DELETE 用于下面的失败清理
        using var service = PInvoke.CreateService(
            manager,
            spec.ServiceName,
            spec.DisplayName,
            PInvoke.SERVICE_CHANGE_CONFIG | PInvoke.SERVICE_START | PInvoke.SERVICE_QUERY_STATUS | (uint)FILE_ACCESS_RIGHTS.DELETE,
            ENUM_SERVICE_TYPE.SERVICE_WIN32_OWN_PROCESS,
            SERVICE_START_TYPE.SERVICE_AUTO_START,
            SERVICE_ERROR.SERVICE_ERROR_NORMAL,
            binaryPath,
            lpLoadOrderGroup: null,
            lpDependencies: null,
            lpServiceStartName: null,
            lpPassword: null);
        if (service.IsInvalid)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "CreateService failed");
        }

        try
        {
            SetDescription(service, spec.Description);
            SetFailureActions(service, spec.RestartDelays, spec.FailureResetPeriod);
        }
        catch
        {
            // 服务已经创建但配置不完整：删除后再抛出，调用方只需处理“未创建”一种状态
            PInvoke.DeleteService(service);
            throw;
        }

        return Task.CompletedTask;
    }

    public Task DeleteAsync(string serviceName, CancellationToken cancellationToken)
    {
        ValidateServiceName(serviceName);
        cancellationToken.ThrowIfCancellationRequested();

        using var manager = OpenManager(PInvoke.SC_MANAGER_CONNECT);
        using var service = PInvoke.OpenService(manager, serviceName, (uint)FILE_ACCESS_RIGHTS.DELETE);
        if (service.IsInvalid)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "OpenService failed");
        }

        if (!PInvoke.DeleteService(service))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "DeleteService failed");
        }

        return Task.CompletedTask;
    }

    public async Task StartAsync(string serviceName, TimeSpan timeout, CancellationToken cancellationToken)
    {
        ValidateServiceName(serviceName);
        using var controller = new ServiceController(serviceName);
        if (controller.Status == ServiceControllerStatus.Stopped)
        {
            controller.Start();
        }

        await WaitForStatusAsync(controller, ServiceControllerStatus.Running, timeout, cancellationToken).ConfigureAwait(false);
    }

    public async Task StopAsync(string serviceName, TimeSpan timeout, CancellationToken cancellationToken)
    {
        ValidateServiceName(serviceName);
        using var controller = new ServiceController(serviceName);
        var status = controller.Status;
        if (status == ServiceControllerStatus.Stopped)
        {
            return;
        }

        if (status != ServiceControllerStatus.StopPending)
        {
            controller.Stop();
        }

        await WaitForStatusAsync(controller, ServiceControllerStatus.Stopped, timeout, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>防止“未加引号的服务路径”漏洞（MITRE T1574.009）：路径必须是完整路径，整体加引号。</summary>
    internal static string QuoteExecutablePath(string executablePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executablePath);
        if (executablePath.Contains('"', StringComparison.Ordinal) || !Path.IsPathFullyQualified(executablePath))
        {
            throw new ArgumentException("The service executable path must be a fully qualified path without quotes.", nameof(executablePath));
        }

        return $"\"{executablePath}\"";
    }

    private static void ValidateServiceName(string serviceName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceName);
        if (serviceName.AsSpan().IndexOfAny('\\', '/') >= 0)
        {
            throw new ArgumentException("Service names must not contain path separators.", nameof(serviceName));
        }
    }

    private static CloseServiceHandleSafeHandle OpenManager(uint desiredAccess)
    {
        var manager = PInvoke.OpenSCManager(null, null, desiredAccess);
        if (manager.IsInvalid)
        {
            var error = Marshal.GetLastPInvokeError();
            manager.Dispose();
            throw new Win32Exception(error, "OpenSCManager failed");
        }

        return manager;
    }

    // ServiceController 不提供二进制路径；服务配置的注册表项对普通用户可读
    private static string? ReadImagePath(string serviceName)
    {
        using var key = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{serviceName}");
        return key?.GetValue("ImagePath", null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
    }

    private static unsafe void SetDescription(SafeHandle service, string description)
    {
        fixed (char* text = description)
        {
            var info = new SERVICE_DESCRIPTIONW { lpDescription = new PWSTR(text) };
            if (!PInvoke.ChangeServiceConfig2W(service, SERVICE_CONFIG.SERVICE_CONFIG_DESCRIPTION, &info))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError(), "ChangeServiceConfig2(description) failed");
            }
        }
    }

    private static unsafe void SetFailureActions(SafeHandle service, IReadOnlyList<TimeSpan> restartDelays, TimeSpan resetPeriod)
    {
        var actions = new SC_ACTION[restartDelays.Count];
        for (var i = 0; i < actions.Length; i++)
        {
            actions[i] = new SC_ACTION
            {
                Type = SC_ACTION_TYPE.SC_ACTION_RESTART,
                Delay = checked((uint)restartDelays[i].TotalMilliseconds),
            };
        }

        fixed (SC_ACTION* actionsPointer = actions)
        {
            var failureActions = new SERVICE_FAILURE_ACTIONSW
            {
                dwResetPeriod = checked((uint)resetPeriod.TotalSeconds),
                cActions = (uint)actions.Length,
                lpsaActions = actionsPointer,
            };
            if (!PInvoke.ChangeServiceConfig2W(service, SERVICE_CONFIG.SERVICE_CONFIG_FAILURE_ACTIONS, &failureActions))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError(), "ChangeServiceConfig2(failure actions) failed");
            }
        }

        // 非零退出码（未崩溃）也触发恢复动作：致命错误时服务以退出码 1 退出（ADR-0006 §4）
        var flag = new SERVICE_FAILURE_ACTIONS_FLAG { fFailureActionsOnNonCrashFailures = true };
        if (!PInvoke.ChangeServiceConfig2W(service, SERVICE_CONFIG.SERVICE_CONFIG_FAILURE_ACTIONS_FLAG, &flag))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "ChangeServiceConfig2(failure actions flag) failed");
        }
    }

    private async Task WaitForStatusAsync(
        ServiceController controller,
        ServiceControllerStatus desired,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var started = _timeProvider.GetTimestamp();
        var sawPending = false;
        while (true)
        {
            controller.Refresh();
            var status = controller.Status;
            if (status == desired)
            {
                return;
            }

            sawPending |= status is ServiceControllerStatus.StartPending or ServiceControllerStatus.StopPending;
            if (desired == ServiceControllerStatus.Running && status == ServiceControllerStatus.Stopped && sawPending)
            {
                throw new InvalidOperationException($"Service '{controller.ServiceName}' stopped while starting.");
            }

            if (_timeProvider.GetElapsedTime(started) >= timeout)
            {
                throw new System.TimeoutException($"Service '{controller.ServiceName}' did not reach {desired} within {timeout}.");
            }

            await Task.Delay(PollInterval, _timeProvider, cancellationToken).ConfigureAwait(false);
        }
    }
}
