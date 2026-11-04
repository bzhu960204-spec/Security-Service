namespace Bulwark.Core.Events;

public enum EventOutcome
{
    Observed,
    Allowed,
    Blocked,
    Simulated,
    Reverted,
    Failed,
}
