namespace Bulwark.Core.Events;

public static class EventKinds
{
    public const string ServiceStarted = "service.started";
    public const string ServiceStopped = "service.stopped";
    public const string SafetyCeiling = "safety.ceiling";
    public const string MutationApplied = "mutation.applied";
    public const string MutationSimulated = "mutation.simulated";
    public const string MutationFailed = "mutation.failed";
    public const string MutationReverted = "mutation.reverted";
    public const string MutationRevertFailed = "mutation.revert_failed";
    public const string AdminPanic = "admin.panic";
}
