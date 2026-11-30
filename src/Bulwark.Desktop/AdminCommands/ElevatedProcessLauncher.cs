using System.ComponentModel;
using System.Diagnostics;

namespace Bulwark.Desktop.AdminCommands;

/// <summary>ShellExecuteEx + runas。参数只经 <see cref="ProcessStartInfo.ArgumentList"/> 传入，绝不拼接 Arguments。</summary>
internal sealed class ElevatedProcessLauncher : IElevatedProcessLauncher
{
    private const int ErrorCancelled = 1223; // ERROR_CANCELLED：用户在 UAC 中点了“否”

    public async Task<int> RunElevatedAsync(string fileName, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        var startInfo = CreateStartInfo(fileName, arguments);

        Process? process;
        try
        {
            // UAC 提示期间 ShellExecuteEx 会阻塞，不在 UI 线程上等待
            process = await Task.Run(() => Process.Start(startInfo), cancellationToken).ConfigureAwait(false);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
        {
            throw new OperationCanceledException("The user declined the elevation prompt.", ex);
        }

        if (process is null)
        {
            throw new InvalidOperationException("The elevated process did not start.");
        }

        using (process)
        {
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            return process.ExitCode;
        }
    }

    internal static ProcessStartInfo CreateStartInfo(string fileName, IReadOnlyList<string> arguments)
    {
        ArgumentException.ThrowIfNullOrEmpty(fileName);
        ArgumentNullException.ThrowIfNull(arguments);

        var startInfo = new ProcessStartInfo
        {
            FileName = fileName,
            UseShellExecute = true,
            Verb = "runas",
            // runas 无法重定向输出（ADR-0003 §6），控制台窗口没有用处
            WindowStyle = ProcessWindowStyle.Hidden,
        };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        return startInfo;
    }
}
