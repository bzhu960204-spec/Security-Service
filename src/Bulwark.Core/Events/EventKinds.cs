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
    public const string AdminSetFeatureMode = "admin.setFeatureMode";
    public const string AdminRestartFeature = "admin.restartFeature";
    public const string AdminRevertMutation = "admin.revertMutation";
    public const string AdminStartDefenderCustomScan = "admin.startDefenderCustomScan";
    public const string AdminGetDefenderThreatDetails = "admin.getDefenderThreatDetails";

    public const string UserRunComplianceCheck = "user.runComplianceCheck";
    public const string UserStartDefenderScan = "user.startDefenderScan";
    public const string UserUpdateDefenderSignatures = "user.updateDefenderSignatures";

    public const string DefenderScanStarted = "defender.scan_started";
    public const string DefenderScanCompleted = "defender.scan_completed";
    public const string DefenderThreatDetected = "defender.threat_detected";
    public const string DefenderProtectionChanged = "defender.protection_changed";

    public const string ComplianceStatusChanged = "compliance.status_changed";

    public const string AutostartAdded = "autostart.added";
    public const string AutostartModified = "autostart.modified";
    public const string AutostartRemoved = "autostart.removed";
    public const string AutostartRepeatBlocked = "autostart.repeat_blocked";

    public const string ActivityIngestGap = "activity.ingest_gap";
}
