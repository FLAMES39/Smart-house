//namespace SmartHouse.Modules.Execution.Constants;

//public static class ExecutionIntelligenceConstants
//{
//    public const string RightCode = "executionintelligence";
//    public const string DefaultQueue = "critical";
//    public const string DefaultRecurringJobId = "execution-predictive-intelligence";
//    public const string DefaultRecoveryJobId = "execution-intelligence-recovery";
//    public const string DefaultEvaluationJobId = "execution-intelligence-evaluation";
//    public const string DefaultRetentionJobId = "execution-intelligence-retention";

//    public static class RunStatus { public const string Running="Running"; public const string Completed="Completed"; public const string Failed="Failed"; public const string Abandoned="Abandoned"; }
//    public static class RecommendationStatus { public const string Open="Open"; public const string Accepted="Accepted"; public const string Dismissed="Dismissed"; public const string Completed="Completed"; public const string Expired="Expired"; }
//    public static class ModelStatus { public const string Draft="Draft"; public const string PendingApproval="PendingApproval"; public const string Active="Active"; public const string Retired="Retired"; public const string Rejected="Rejected"; }
//    public static class RiskLevel { public const string Low="Low"; public const string Moderate="Moderate"; public const string High="High"; public const string Critical="Critical"; }
//    public static class Events
//    {
//        public const string IntelligenceRunCompleted="IntelligenceRunCompleted";
//        public const string IntelligenceRunFailed="IntelligenceRunFailed";
//        public const string TaskForecastChanged="TaskForecastChanged";
//        public const string ProjectForecastChanged="ProjectForecastChanged";
//        public const string CriticalTaskRiskDetected="CriticalTaskRiskDetected";
//        public const string RecommendationGenerated="RecommendationGenerated";
//        public const string RecommendationAccepted="RecommendationAccepted";
//        public const string RecommendationDismissed="RecommendationDismissed";
//        public const string ModelDriftDetected="ModelDriftDetected";
//    }
//}


namespace SmartHouse.Modules.Execution.Constants;

public static class ExecutionIntelligenceConstants
{
    public const string RightCode =
        Stage12Constants.ExecutionControlRightCode;

    public const string DefaultQueue =
        "critical";

    public const string DefaultRecurringJobId =
        "execution-predictive-intelligence";

    public const string DefaultRecoveryJobId =
        "execution-intelligence-recovery";

    public const string DefaultEvaluationJobId =
        "execution-intelligence-evaluation";

    public const string DefaultRetentionJobId =
        "execution-intelligence-retention";

    public static class RunStatus
    {
        public const string Running = "Running";
        public const string Completed = "Completed";
        public const string Failed = "Failed";
        public const string Abandoned = "Abandoned";
    }

    public static class RecommendationStatus
    {
        public const string Open = "Open";
        public const string Accepted = "Accepted";
        public const string Dismissed = "Dismissed";
        public const string Completed = "Completed";
        public const string Expired = "Expired";
    }

    public static class ModelStatus
    {
        public const string Draft = "Draft";
        public const string PendingApproval =
            "PendingApproval";

        public const string Active = "Active";
        public const string Retired = "Retired";
        public const string Rejected = "Rejected";
    }

    public static class RiskLevel
    {
        public const string Low = "Low";
        public const string Moderate = "Moderate";
        public const string High = "High";
        public const string Critical = "Critical";
    }

    public static class ForecastStatus
    {
        public const string OnTrack = "OnTrack";
        public const string AtRisk = "AtRisk";
        public const string ForecastLate =
            "ForecastLate";

        public const string Completed = "Completed";
    }

    public static class SignalCode
    {
        public const string SchedulePressure =
            "SchedulePressure";

        public const string ProgressVelocity =
            "ProgressVelocity";

        public const string DependencyExposure =
            "DependencyExposure";

        public const string BlockedState =
            "BlockedState";

        public const string PausedState =
            "PausedState";

        public const string ReworkFrequency =
            "ReworkFrequency";

        public const string StaleActivity =
            "StaleActivity";

        public const string ResourceConcentration =
            "ResourceConcentration";

        public const string ResourceOverload =
            "ResourceOverload";

        public const string DataQuality =
            "DataQuality";
    }

    public static class Events
    {
        public const string IntelligenceRunCompleted =
            "IntelligenceRunCompleted";

        public const string IntelligenceRunFailed =
            "IntelligenceRunFailed";

        public const string TaskForecastChanged =
            "TaskForecastChanged";

        public const string ProjectForecastChanged =
            "ProjectForecastChanged";

        public const string CriticalTaskRiskDetected =
            "CriticalTaskRiskDetected";

        public const string RecommendationGenerated =
            "RecommendationGenerated";

        public const string RecommendationAccepted =
            "RecommendationAccepted";

        public const string RecommendationDismissed =
            "RecommendationDismissed";

        public const string ModelDriftDetected =
            "ModelDriftDetected";
    }
}
