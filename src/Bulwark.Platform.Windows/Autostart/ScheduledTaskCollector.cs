using System.Runtime.InteropServices;

using Bulwark.Core.Autostart;

using Windows.Win32.Foundation;
using Windows.Win32.System.TaskScheduler;

using TaskSchedulerClass = Windows.Win32.System.TaskScheduler.TaskScheduler;

namespace Bulwark.Platform.Windows.Autostart;

/// <summary>
/// 计划任务（ADR-0011 §2.1）：通过任务计划程序 COM 接口递归所有文件夹（包括隐藏任务），
/// 只收集有开机 / 登录 / 空闲 / 定时 / 每日 / 每周 / 每月 / 事件触发器的任务。只读；COM 对象用完即释放。
/// </summary>
internal sealed class ScheduledTaskCollector : IAutostartLocationCollector
{
    internal const string PartialReason = "部分计划任务无法读取";

    public string Name => "scheduled-tasks";

    public IReadOnlyList<(AutostartKind Kind, AutostartScope Scope)> Locations { get; } = [(AutostartKind.ScheduledTask, AutostartScope.Machine)];

    public string FailureReason => "无法读取计划任务";

    /// <summary>属于自启动的触发器类型的中文名；其他类型（注册时、会话状态变化等）为 null。</summary>
    internal static string? DescribeTrigger(TASK_TRIGGER_TYPE2 type) => type switch
    {
        TASK_TRIGGER_TYPE2.TASK_TRIGGER_BOOT => "开机",
        TASK_TRIGGER_TYPE2.TASK_TRIGGER_LOGON => "登录",
        TASK_TRIGGER_TYPE2.TASK_TRIGGER_IDLE => "空闲",
        TASK_TRIGGER_TYPE2.TASK_TRIGGER_TIME => "定时",
        TASK_TRIGGER_TYPE2.TASK_TRIGGER_DAILY => "每天",
        TASK_TRIGGER_TYPE2.TASK_TRIGGER_WEEKLY => "每周",
        TASK_TRIGGER_TYPE2.TASK_TRIGGER_MONTHLY or TASK_TRIGGER_TYPE2.TASK_TRIGGER_MONTHLYDOW => "每月",
        TASK_TRIGGER_TYPE2.TASK_TRIGGER_EVENT => "事件",
        _ => null,
    };

    public Task CollectAsync(AutostartCollectionContext context, AutostartSourceResult result, CancellationToken cancellationToken)
    {
        var partial = false;
        result.Read(AutostartKind.ScheduledTask, AutostartScope.Machine, null, FailureReason, entries =>
        {
            var service = (ITaskService)new TaskSchedulerClass();
            try
            {
                // 连接本机、当前身份：VARIANT 参数全部为空（null 封送为 VT_EMPTY，接口声明为非空 object 只是生成器的写法）
                service.Connect(null!, null!, null!, null!);
                ITaskFolder root;
                var rootPath = Marshal.StringToBSTR(@"\");
                try
                {
                    service.GetFolder((BSTR)rootPath, out root);
                }
                finally
                {
                    Marshal.FreeBSTR(rootPath);
                }

                try
                {
                    partial |= ReadFolder(context, root, entries, cancellationToken);
                }
                finally
                {
                    Release(root);
                }
            }
            finally
            {
                Release(service);
            }
        });

        if (partial)
        {
            // 以普通用户运行时部分文件夹 / 任务不可读：照常返回其他任务，但整个位置记为部分失败（ADR-0011 §2.3）
            result.AddError(AutostartKind.ScheduledTask, AutostartScope.Machine, null, PartialReason);
        }

        return Task.CompletedTask;
    }

    /// <summary>返回是否有读不到的文件夹或任务。</summary>
    private static bool ReadFolder(AutostartCollectionContext context, ITaskFolder folder, List<AutostartEntry> entries, CancellationToken cancellationToken)
    {
        var partial = false;
        IRegisteredTaskCollection? tasks = null;
        try
        {
            folder.GetTasks((int)TASK_ENUM_FLAGS.TASK_ENUM_HIDDEN, out tasks);
            var count = tasks.Count;
            for (var i = 1; i <= count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                IRegisteredTask? task = null;
                try
                {
                    tasks.get_Item(i, out task);
                    if (ReadTask(context, task) is { } entry)
                    {
                        entries.Add(entry);
                    }
                }
                catch (Exception ex) when (ex is COMException or UnauthorizedAccessException)
                {
                    partial = true;
                }
                finally
                {
                    Release(task);
                }
            }
        }
        catch (Exception ex) when (ex is COMException or UnauthorizedAccessException)
        {
            partial = true;
        }
        finally
        {
            Release(tasks);
        }

        ITaskFolderCollection? folders = null;
        try
        {
            folder.GetFolders(0, out folders);
            var count = folders.Count;
            for (var i = 1; i <= count; i++)
            {
                ITaskFolder? child = null;
                try
                {
                    folders.get_Item(i, out child);
                    partial |= ReadFolder(context, child, entries, cancellationToken);
                }
                catch (Exception ex) when (ex is COMException or UnauthorizedAccessException)
                {
                    partial = true;
                }
                finally
                {
                    Release(child);
                }
            }
        }
        catch (Exception ex) when (ex is COMException or UnauthorizedAccessException)
        {
            partial = true;
        }
        finally
        {
            Release(folders);
        }

        return partial;
    }

    private static AutostartEntry? ReadTask(AutostartCollectionContext context, IRegisteredTask task)
    {
        var definition = task.Definition;
        try
        {
            var triggers = ReadTriggers(definition);
            if (triggers.Count == 0)
            {
                return null;
            }

            var (command, image) = ReadAction(context, definition);
            return AutostartSourceResult.Entry(
                AutostartKind.ScheduledTask,
                AutostartScope.Machine,
                null,
                Take(task.Path),
                Take(task.Name),
                command,
                image,
                enabled: task.Enabled,
                "触发器：" + string.Join("、", triggers));
        }
        finally
        {
            Release(definition);
        }
    }

    private static List<string> ReadTriggers(ITaskDefinition definition)
    {
        var names = new List<string>();
        var triggers = definition.Triggers;
        try
        {
            var count = triggers.Count;
            for (var i = 1; i <= count; i++)
            {
                triggers.get_Item(i, out var trigger);
                try
                {
                    if (DescribeTrigger(trigger.Type) is { } name && !names.Contains(name))
                    {
                        names.Add(name);
                    }
                }
                finally
                {
                    Release(trigger);
                }
            }
        }
        finally
        {
            Release(triggers);
        }

        return names;
    }

    // Command = 第一个“执行”动作的 Path + Arguments；没有“执行”动作时为 COM 处理程序，ImagePath 为 null
    private static (string Command, ResolvedImage? Image) ReadAction(AutostartCollectionContext context, ITaskDefinition definition)
    {
        string? comHandler = null;
        var actions = definition.Actions;
        try
        {
            var count = actions.Count;
            for (var i = 1; i <= count; i++)
            {
                actions.get_Item(i, out var action);
                try
                {
                    if (action is IExecAction exec)
                    {
                        var path = Take(exec.Path);
                        var arguments = Take(exec.Arguments);
                        var command = arguments.Length == 0 ? path : $"{path} {arguments}";
                        var expander = context.MachineExpander;
                        var expandedPath = expander.Expand(path).Trim().Trim('"');
                        var image = expandedPath.Length == 0 ? null : context.Resolve($"\"{expandedPath}\" {expander.Expand(arguments)}");
                        return (command, image);
                    }

                    if (comHandler is null && action is IComHandlerAction handler)
                    {
                        comHandler = Take(handler.ClassId);
                    }
                }
                finally
                {
                    Release(action);
                }
            }
        }
        finally
        {
            Release(actions);
        }

        return (comHandler is null ? "（没有可执行的操作）" : $"COM 处理程序 {comHandler}", null);
    }

    // 属性返回的 BSTR 由调用方释放
    private static string Take(BSTR value)
    {
        try
        {
            return value.ToString() ?? string.Empty;
        }
        finally
        {
            if (value != default)
            {
                Marshal.FreeBSTR(value);
            }
        }
    }

    private static void Release(object? comObject)
    {
        if (comObject is not null && Marshal.IsComObject(comObject))
        {
            Marshal.ReleaseComObject(comObject);
        }
    }
}
