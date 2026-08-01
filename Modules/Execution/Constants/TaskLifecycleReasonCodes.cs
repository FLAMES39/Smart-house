namespace SmartHouse.Modules.Execution.Constants;

public static class TaskLifecycleReasonCodes
{
    public static class Pause
    {
        public const string ResourceUnavailable = "ResourceUnavailable";
        public const string AwaitingDecision = "AwaitingDecision";
        public const string ScheduleHold = "ScheduleHold";
        public const string ExternalDependency = "ExternalDependency";
        public const string Other = "Other";

        public static IReadOnlySet<string> All { get; } =
            new HashSet<string>(
                [
                    ResourceUnavailable,
                    AwaitingDecision,
                    ScheduleHold,
                    ExternalDependency,
                    Other
                ],
                StringComparer.OrdinalIgnoreCase);
    }

    public static class Block
    {
        public const string Dependency = "Dependency";
        public const string Resource = "Resource";
        public const string Technical = "Technical";
        public const string Budget = "Budget";
        public const string Quality = "Quality";
        public const string Customer = "Customer";
        public const string Scope = "Scope";
        public const string Compliance = "Compliance";
        public const string External = "External";
        public const string Other = "Other";

        public static IReadOnlySet<string> All { get; } =
            new HashSet<string>(
                [
                    Dependency,
                    Resource,
                    Technical,
                    Budget,
                    Quality,
                    Customer,
                    Scope,
                    Compliance,
                    External,
                    Other
                ],
                StringComparer.OrdinalIgnoreCase);
    }

    public static class Cancel
    {
        public const string ScopeRemoved = "ScopeRemoved";
        public const string DuplicateWork = "DuplicateWork";
        public const string NoLongerRequired = "NoLongerRequired";
        public const string Replaced = "Replaced";
        public const string ComplianceDecision = "ComplianceDecision";
        public const string Other = "Other";

        public static IReadOnlySet<string> All { get; } =
            new HashSet<string>(
                [
                    ScopeRemoved,
                    DuplicateWork,
                    NoLongerRequired,
                    Replaced,
                    ComplianceDecision,
                    Other
                ],
                StringComparer.OrdinalIgnoreCase);
    }

    public static class Reopen
    {
        public const string DefectDiscovered = "DefectDiscovered";
        public const string AcceptanceFailure = "AcceptanceFailure";
        public const string ScopeCorrection = "ScopeCorrection";
        public const string QualityReassessment = "QualityReassessment";
        public const string CustomerRequest = "CustomerRequest";
        public const string ComplianceFinding = "ComplianceFinding";
        public const string Other = "Other";

        public static IReadOnlySet<string> All { get; } =
            new HashSet<string>(
                [
                    DefectDiscovered,
                    AcceptanceFailure,
                    ScopeCorrection,
                    QualityReassessment,
                    CustomerRequest,
                    ComplianceFinding,
                    Other
                ],
                StringComparer.OrdinalIgnoreCase);
    }
}
