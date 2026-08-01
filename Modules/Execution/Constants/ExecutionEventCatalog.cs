using SmartHouse.Modules.Execution.Constants;
//using SmartHouse.Modules.Execution.Intelligence.Constants;

namespace SmartHouse.Modules.Execution.Integration.Constants;

public static class ExecutionEventCatalog
{
    public static IReadOnlySet<string> KnownEventTypes { get; } =
        new HashSet<string>(
            [
                // Existing task execution events
                ExecutionEventTypes.TaskStarted,
                ExecutionEventTypes.TaskProgressRecorded,
                ExecutionEventTypes.TaskPaused,
                ExecutionEventTypes.TaskResumed,
                ExecutionEventTypes.TaskBlocked,
                ExecutionEventTypes.TaskUnblocked,
                ExecutionEventTypes.TaskCancelled,
                ExecutionEventTypes.CancelledTaskRestored,

                // Completion verification events
                ExecutionEventTypes.TaskSubmittedForVerification,
                ExecutionEventTypes.TaskCompletionApprovalAdvanced,
                ExecutionEventTypes.TaskCompletionApprovalSuperseded,
                ExecutionEventTypes.TaskCompletionVerified,
                ExecutionEventTypes.TaskReturnedForRework,

                // Reopen workflow events
                ExecutionEventTypes.TaskReopenRequested,
                ExecutionEventTypes.TaskReopenApprovalAdvanced,
                ExecutionEventTypes.TaskReopenRejected,
                ExecutionEventTypes.TaskReopenSuperseded,
                ExecutionEventTypes.TaskReopened,

                // Rollup events
                ExecutionEventTypes.ParentTaskRollupRecalculated,
                ExecutionEventTypes.ProjectProgressRecalculated,

                // Stage 11 intelligence run events
                ExecutionIntelligenceEventTypes
                    .ExecutionIntelligenceRunCompleted,
                ExecutionIntelligenceEventTypes
                    .ExecutionIntelligenceRunFailed,

                // Stage 11 forecast events
                ExecutionIntelligenceEventTypes.TaskRiskChanged,
                ExecutionIntelligenceEventTypes.TaskForecastChanged,
                ExecutionIntelligenceEventTypes.ProjectForecastChanged,
                ExecutionIntelligenceEventTypes
                    .CriticalTaskRiskDetected,

                // Stage 11 recommendation events
                ExecutionIntelligenceEventTypes
                    .IntelligenceRecommendationGenerated,
                ExecutionIntelligenceEventTypes
                    .IntelligenceRecommendationAccepted,
                ExecutionIntelligenceEventTypes
                    .IntelligenceRecommendationDismissed,
                ExecutionIntelligenceEventTypes
                    .IntelligenceRecommendationCompleted,

                // Stage 11 model-governance events
                ExecutionIntelligenceEventTypes
                    .IntelligenceModelApproved,
                ExecutionIntelligenceEventTypes
                    .IntelligenceModelRejected,
                ExecutionIntelligenceEventTypes
                    .IntelligenceModelRetired,
                ExecutionIntelligenceEventTypes
                    .IntelligenceModelDriftWarning,
                ExecutionIntelligenceEventTypes
                    .IntelligenceModelDriftCritical,

                // Stage 11 evaluation events
                ExecutionIntelligenceEventTypes
                    .ForecastOutcomeCaptured,
                ExecutionIntelligenceEventTypes
                    .ForecastEvaluationCompleted
            ],
            StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<string> ResolveRealtimeTopics(
        string eventType)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(eventType);

        var topics = new HashSet<string>(
            StringComparer.OrdinalIgnoreCase);

        AddExecutionTopics(eventType, topics);
        AddIntelligenceTopics(eventType, topics);

        return topics.ToArray();
    }

    private static void AddExecutionTopics(
        string eventType,
        ISet<string> topics)
    {
        if (!Is(
                eventType,
                ExecutionEventTypes.ParentTaskRollupRecalculated,
                ExecutionEventTypes.ProjectProgressRecalculated))
        {
            topics.Add(
                ExecutionRealtimeEventNames.TaskExecutionChanged);
        }

        if (Is(
                eventType,
                ExecutionEventTypes.TaskProgressRecorded,
                ExecutionEventTypes.TaskCompletionVerified,
                ExecutionEventTypes.TaskReturnedForRework,
                ExecutionEventTypes.TaskCancelled,
                ExecutionEventTypes.CancelledTaskRestored,
                ExecutionEventTypes.TaskReopened,
                ExecutionEventTypes.ParentTaskRollupRecalculated,
                ExecutionEventTypes.ProjectProgressRecalculated))
        {
            topics.Add(
                ExecutionRealtimeEventNames.ProjectProgressChanged);
        }

        if (Is(
                eventType,
                ExecutionEventTypes.TaskSubmittedForVerification,
                ExecutionEventTypes.TaskCompletionApprovalAdvanced,
                ExecutionEventTypes.TaskCompletionApprovalSuperseded,
                ExecutionEventTypes.TaskCompletionVerified,
                ExecutionEventTypes.TaskReturnedForRework))
        {
            topics.Add(
                ExecutionRealtimeEventNames.VerificationQueueChanged);
        }

        if (Is(
                eventType,
                ExecutionEventTypes.TaskReopenRequested,
                ExecutionEventTypes.TaskReopenApprovalAdvanced,
                ExecutionEventTypes.TaskReopenRejected,
                ExecutionEventTypes.TaskReopenSuperseded,
                ExecutionEventTypes.TaskReopened))
        {
            topics.Add(
                ExecutionRealtimeEventNames.ReopenWorkflowQueueChanged);
        }
    }

    private static void AddIntelligenceTopics(
        string eventType,
        ISet<string> topics)
    {
        if (Is(
                eventType,
                ExecutionIntelligenceEventTypes
                    .ExecutionIntelligenceRunCompleted,
                ExecutionIntelligenceEventTypes
                    .ExecutionIntelligenceRunFailed,
                ExecutionIntelligenceEventTypes.TaskRiskChanged,
                ExecutionIntelligenceEventTypes.TaskForecastChanged,
                ExecutionIntelligenceEventTypes.ProjectForecastChanged,
                ExecutionIntelligenceEventTypes
                    .CriticalTaskRiskDetected,
                ExecutionIntelligenceEventTypes
                    .ForecastOutcomeCaptured,
                ExecutionIntelligenceEventTypes
                    .ForecastEvaluationCompleted))
        {
            topics.Add(
                ExecutionRealtimeEventNames
                    .ExecutionIntelligenceChanged);
        }

        if (Is(
                eventType,
                ExecutionIntelligenceEventTypes.TaskRiskChanged,
                ExecutionIntelligenceEventTypes.TaskForecastChanged,
                ExecutionIntelligenceEventTypes
                    .CriticalTaskRiskDetected))
        {
            topics.Add(
                ExecutionRealtimeEventNames.TaskExecutionChanged);
        }

        if (Is(
                eventType,
                ExecutionIntelligenceEventTypes.ProjectForecastChanged,
                ExecutionIntelligenceEventTypes
                    .ExecutionIntelligenceRunCompleted))
        {
            topics.Add(
                ExecutionRealtimeEventNames.ProjectProgressChanged);
        }

        if (Is(
                eventType,
                ExecutionIntelligenceEventTypes
                    .IntelligenceRecommendationGenerated,
                ExecutionIntelligenceEventTypes
                    .IntelligenceRecommendationAccepted,
                ExecutionIntelligenceEventTypes
                    .IntelligenceRecommendationDismissed,
                ExecutionIntelligenceEventTypes
                    .IntelligenceRecommendationCompleted))
        {
            topics.Add(
                ExecutionRealtimeEventNames.RecommendationChanged);

            topics.Add(
                ExecutionRealtimeEventNames
                    .ExecutionIntelligenceChanged);
        }

        if (Is(
                eventType,
                ExecutionIntelligenceEventTypes
                    .IntelligenceModelApproved,
                ExecutionIntelligenceEventTypes
                    .IntelligenceModelRejected,
                ExecutionIntelligenceEventTypes
                    .IntelligenceModelRetired,
                ExecutionIntelligenceEventTypes
                    .IntelligenceModelDriftWarning,
                ExecutionIntelligenceEventTypes
                    .IntelligenceModelDriftCritical,
                ExecutionIntelligenceEventTypes
                    .ForecastEvaluationCompleted))
        {
            topics.Add(
                ExecutionRealtimeEventNames.ModelHealthChanged);

            topics.Add(
                ExecutionRealtimeEventNames
                    .ExecutionIntelligenceChanged);
        }
    }

    private static bool Is(
        string eventType,
        params string[] candidates)
    {
        return candidates.Contains(
            eventType,
            StringComparer.OrdinalIgnoreCase);
    }
}