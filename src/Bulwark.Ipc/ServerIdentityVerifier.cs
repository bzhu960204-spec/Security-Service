using System.ComponentModel;
using System.Runtime.InteropServices;

using Microsoft.Win32.SafeHandles;

using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Services;
using Windows.Win32.System.Threading;

namespace Bulwark.Ipc;

/// <summary>Production 客户端对管道服务端的身份校验（ADR-0003 §5）：SCM 进程号 + 映像路径，两项都必须通过。</summary>
internal static class ServerIdentityVerifier
{
    /// <summary>与 Service 中的 ServiceHost.ServiceName 一致，由测试保证。</summary>
    internal const string ServiceName = "BulwarkService";

    private const int ErrorServiceDoesNotExist = 1060;

    /// <summary>%ProgramFiles%\Bulwark\Bulwark.Service.exe</summary>
    internal static string ExpectedServiceImagePath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        "Bulwark",
        "Bulwark.Service.exe");

    /// <summary>实际路径必须已经是规范形式，再与期望路径不区分大小写比较；任何无法规范化的输入都视为不可信。</summary>
    internal static bool IsTrustedServerImage(string actualImagePath, string expectedImagePath)
    {
        if (string.IsNullOrWhiteSpace(actualImagePath) || string.IsNullOrWhiteSpace(expectedImagePath))
        {
            return false;
        }

        // QueryFullProcessImageName 返回的是规范路径；规范化会去掉段末的 '.' 和空格、改写 '/' 和 '..'，
        // 凡是需要规范化才相等的一律不信任
        try
        {
            if (!string.Equals(Path.GetFullPath(actualImagePath), actualImagePath, StringComparison.Ordinal))
            {
                return false;
            }

            return string.Equals(
                actualImagePath,
                Path.GetFullPath(expectedImagePath),
                StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    /// <summary>服务必须处于 Running，且 SCM 报告的 PID 等于管道服务端 PID。</summary>
    internal static bool IsServicePidMatch(ServiceProcessStatus? scmStatus, int pipeServerProcessId) =>
        scmStatus is { IsRunning: true, ProcessId: > 0 } && scmStatus.ProcessId == pipeServerProcessId;

    /// <summary>失败时抛出 <see cref="ServerIdentityException"/>，任何无法完成的校验都按失败处理（失败即关闭）。</summary>
    internal static void Verify(SafePipeHandle pipe)
    {
        ArgumentNullException.ThrowIfNull(pipe);

        int serverProcessId;
        ServiceProcessStatus? scmStatus;
        try
        {
            serverProcessId = GetPipeServerProcessId(pipe);
            scmStatus = QueryServiceStatus();
        }
        catch (Win32Exception ex)
        {
            throw new ServerIdentityException("Could not query the pipe server or the service control manager.", ex);
        }

        if (!IsServicePidMatch(scmStatus, serverProcessId))
        {
            throw new ServerIdentityException("The pipe server is not the process reported as running by the service control manager.");
        }

        string imagePath;
        try
        {
            imagePath = QueryProcessImagePath(serverProcessId);
        }
        catch (Win32Exception ex)
        {
            throw new ServerIdentityException("Could not query the image path of the pipe server process.", ex);
        }

        if (!IsTrustedServerImage(imagePath, ExpectedServiceImagePath))
        {
            throw new ServerIdentityException("The pipe server process image is not the installed Bulwark service executable.");
        }
    }

    private static int GetPipeServerProcessId(SafePipeHandle pipe)
    {
        if (!PInvoke.GetNamedPipeServerProcessId(pipe, out var processId))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "GetNamedPipeServerProcessId failed");
        }

        return checked((int)processId);
    }

    // 服务不存在返回 null
    private static ServiceProcessStatus? QueryServiceStatus()
    {
        using var manager = PInvoke.OpenSCManager(null, null, PInvoke.SC_MANAGER_CONNECT);
        if (manager.IsInvalid)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "OpenSCManager failed");
        }

        using var service = PInvoke.OpenService(manager, ServiceName, PInvoke.SERVICE_QUERY_STATUS);
        if (service.IsInvalid)
        {
            var error = Marshal.GetLastPInvokeError();
            return error == ErrorServiceDoesNotExist ? null : throw new Win32Exception(error, "OpenService failed");
        }

        Span<byte> buffer = stackalloc byte[Marshal.SizeOf<SERVICE_STATUS_PROCESS>()];
        if (!PInvoke.QueryServiceStatusEx(service, SC_STATUS_TYPE.SC_STATUS_PROCESS_INFO, buffer, out _))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "QueryServiceStatusEx failed");
        }

        var status = MemoryMarshal.Read<SERVICE_STATUS_PROCESS>(buffer);
        return new ServiceProcessStatus(
            status.dwCurrentState == SERVICE_STATUS_CURRENT_STATE.SERVICE_RUNNING,
            checked((int)status.dwProcessId));
    }

    private static string QueryProcessImagePath(int processId)
    {
        using var process = PInvoke.OpenProcess_SafeHandle(
            PROCESS_ACCESS_RIGHTS.PROCESS_QUERY_LIMITED_INFORMATION,
            false,
            checked((uint)processId));
        if (process.IsInvalid)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "OpenProcess failed");
        }

        // 32767 是 Win32 路径的字符数上限
        var buffer = new char[32768];
        var length = (uint)buffer.Length;
        if (!PInvoke.QueryFullProcessImageName(process, PROCESS_NAME_FORMAT.PROCESS_NAME_WIN32, buffer, ref length))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "QueryFullProcessImageName failed");
        }

        return new string(buffer, 0, checked((int)length));
    }
}
