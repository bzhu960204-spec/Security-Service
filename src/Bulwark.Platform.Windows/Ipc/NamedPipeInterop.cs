using System.ComponentModel;
using System.Runtime.InteropServices;

using Microsoft.Win32.SafeHandles;

using Windows.Win32;

namespace Bulwark.Platform.Windows.Ipc;

public static class NamedPipeInterop
{
    /// <summary>获取管道客户端的进程 ID。只用于日志，不参与授权（PID 可能被复用，ADR-0003 §3）。</summary>
    public static int GetClientProcessId(SafePipeHandle pipe)
    {
        ArgumentNullException.ThrowIfNull(pipe);

        if (!PInvoke.GetNamedPipeClientProcessId(pipe, out var processId))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "GetNamedPipeClientProcessId failed");
        }

        return checked((int)processId);
    }
}
