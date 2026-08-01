namespace SmartHouse.Modules.Execution.Integration.Constants;

public static class ExecutionIntegrationErrorCodes
{
    public const string UnsupportedEvent ="EXECUTION_INTEGRATION.UNSUPPORTED_EVENT";
    public const string InvalidPayload = "EXECUTION_INTEGRATION.INVALID_PAYLOAD";
    public const string PolicyNotConfigured = "EXECUTION_INTEGRATION.POLICY_NOT_CONFIGURED";
    public const string PolicyInvalid = "EXECUTION_INTEGRATION.POLICY_INVALID";
    public const string RecipientResolutionFailed = "EXECUTION_INTEGRATION.RECIPIENT_RESOLUTION_FAILED";
    public const string NotificationDeliveryFailed = "EXECUTION_INTEGRATION.NOTIFICATION_DELIVERY_FAILED";
}

public static class ExecutionRecipientStrategyCodes
{
    public const string None = "NONE";
    public const string TaskAssignedResources = "TASK_ASSIGNED_RESOURCES";
    public const string EventActor = "EVENT_ACTOR";
    public const string EventRequester = "EVENT_REQUESTER";
    public const string VerificationSubmitter = "VERIFICATION_SUBMITTER";
    public const string WorkflowRole = "WORKFLOW_ROLE";
    public const string ReopenCurrentRole = "REOPEN_CURRENT_ROLE";
    public const string ReopenNextRole = "REOPEN_NEXT_ROLE";
    public const string ReopenRequester = "REOPEN_REQUESTER";
    public const string CompletionCurrentRole = "COMPLETION_CURRENT_ROLE";
    public const string CompletionNextRole = "COMPLETION_NEXT_ROLE";
    public const string ProjectResources = "PROJECT_RESOURCES";
    public const string ResourceId = "RESOURCE_ID";
    public const string UserId = "USER_ID";
    public const string TaskAssignedResourcesAndEventActor = "TASK_ASSIGNED_RESOURCES_AND_EVENT_ACTOR";
    public const string TaskAssignedResourcesAndVerificationSubmitter ="TASK_ASSIGNED_RESOURCES_AND_VERIFICATION_SUBMITTER";
    public const string TaskAssignedResourcesAndReopenRequester ="TASK_ASSIGNED_RESOURCES_AND_REOPEN_REQUESTER";

    public static IReadOnlySet<string> All { get; } =
        new HashSet<string>(
            [
                None,
                TaskAssignedResources,
                EventActor,
                EventRequester,
                VerificationSubmitter,
                WorkflowRole,
                ReopenCurrentRole,
                ReopenNextRole,
                ReopenRequester,
                CompletionCurrentRole,
                CompletionNextRole,
                ProjectResources,
                ResourceId,
                UserId,
                TaskAssignedResourcesAndEventActor,
                TaskAssignedResourcesAndVerificationSubmitter,
                TaskAssignedResourcesAndReopenRequester
            ],
            StringComparer.OrdinalIgnoreCase);

    public static bool RequiresParameter(string strategy) =>
        string.Equals(
            strategy,
            WorkflowRole,
            StringComparison.OrdinalIgnoreCase) ||
        string.Equals(
            strategy,
            ResourceId,
            StringComparison.OrdinalIgnoreCase) ||
        string.Equals(
            strategy,
            UserId,
            StringComparison.OrdinalIgnoreCase);
}

public static class ExecutionChannelProviderCodes
{
    public const string System = "SYSTEM";
    public const string Email = "EMAIL";
    public const string Sms = "SMS";
}

public static class ExecutionNotificationDeliveryStatuses
{
    public const string Pending = "Pending";
    public const string Processing = "Processing";
    public const string Retry = "Retry";
    public const string Delivered = "Delivered";
    public const string Skipped = "Skipped";
    public const string DeadLetter = "DeadLetter";
}

public static class ExecutionRealtimeEventNames
{
    public const string ReceiveUpdate = "ReceiveExecutionUpdate";
    public const string TaskExecutionChanged = "TaskExecutionChanged";
    public const string ProjectProgressChanged = "ProjectProgressChanged";
    public const string VerificationQueueChanged = "VerificationQueueChanged";
    public const string ReopenWorkflowQueueChanged = "ReopenWorkflowQueueChanged";
    public const string ExecutionNotificationCreated = "ExecutionNotificationCreated";
    public const string ExecutionIntelligenceChanged ="ExecutionIntelligenceChanged";
    public const string RecommendationChanged ="RecommendationChanged";
    public const string ModelHealthChanged ="ModelHealthChanged";
}
