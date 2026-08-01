namespace SmartHouse.Pages.Progresstracking.Milestones.Constants
{
    public class MilestoneConstants
    {
        public static class MilestoneStatuses
        {
            public const string NotStarted = "Not Started";
            public const string InProgress = "In Progress";
            public const string AtRisk = "At Risk";
            public const string Delayed = "Delayed";
            public const string Completed = "Completed";
            public const string Reopened = "Reopened";
            public const string Cancelled = "Cancelled";

            public static readonly HashSet<string> ValidStatuses = new(StringComparer.OrdinalIgnoreCase)
            {
                NotStarted,
                InProgress,
                AtRisk,
                Delayed,
                Completed,
                Reopened,
                Cancelled
            };
        }

        public static class MilestonePriorities
        {
            public const string Low = "Low";
            public const string Medium = "Medium";
            public const string High = "High";
            public const string Critical = "Critical";

            public static readonly HashSet<string> ValidPriorities = new(StringComparer.OrdinalIgnoreCase)
            {
                Low,
                Medium,
                High,
                Critical
            };
        }

        public static class MilestoneCompletionPolicies
        {
            public const string RequireLinkedTasksComplete = "RequireLinkedTasksComplete";
            public const string AllowWithJustification = "AllowWithJustification";
        }

        public static class MilestoneTaskLinkTypes
        {
            public const string Required = "Required";
            public const string Supporting = "Supporting";
            public const string Optional = "Optional";
        }

        public static class MilestoneHistoryActions
        {
            public const string Created = "Created";
            public const string Updated = "Updated";
            public const string TaskLinked = "Task Linked";
            public const string TaskRemoved = "Task Removed";
            public const string Completed = "Completed";
            public const string Reopened = "Reopened";
            public const string Cancelled = "Cancelled";
        }
        public static class MilestoneWorkflow
        {
            public const string RightCode = "milestone";

            public const string FlowTypeCode = "milestone";
            public const string ModuleName = "milestone";
            public const string SubModuleName = "Milestone";

            public const string TempRequestTable = "tempprojectmilestonerequest";
            public const string TempTaskRequestTable = "tempprojectmilestonetaskrequest";

            public const string StatusSubmitted = "0";
            public const string StatusApproved = "1";
            public const string StatusRejected = "2";
            public const string StatusCancelled = "3";

            public const string TrailSubmitted = "0";
            public const string TrailApproved = "1";
            public const string TrailRejected = "2";

            public const string RequestTypeTaskLink = "TaskLink";
            public const string RequestTypeTaskRemoval = "TaskRemoval";
            public const string RequestTypeCompletion = "Completion";
            public const string RequestTypeReopen = "Reopen";

            public const string TaskActionLink = "Link";
            public const string TaskActionRemove = "Remove";
        }
    }
}
