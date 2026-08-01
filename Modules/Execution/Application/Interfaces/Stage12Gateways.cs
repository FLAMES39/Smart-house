using SmartHouse.Modules.Execution.Ai.Models;
using SmartHouse.Modules.Execution.Application.Models;
using SmartHouse.Modules.Execution.Intelligence.Models;

namespace SmartHouse.Modules.Execution.Application.Interfaces;

public interface IStage12TaskWorkspaceGateway
{
    Task<IReadOnlyList<Stage12TaskRow>> GetTasksAsync(
        CancellationToken cancellationToken = default);
}

public interface IStage12IntelligenceGateway
{
    Task<IReadOnlyList<IntelligenceDashboardRow>> GetDashboardAsync(
        CancellationToken cancellationToken = default);

    Task<CommandFeedback> RunProjectAnalysisAsync(
        string projectCode,
        Guid commandId,
        CancellationToken cancellationToken = default);
}

public interface IStage12ModelGovernanceGateway
{
    Task<IReadOnlyList<ModelGovernanceRow>> GetModelsAsync(
        CancellationToken cancellationToken = default);

    Task<ModelVersionEditorData?> GetVersionEditorAsync(
        Guid baseModelVersionId,
        CancellationToken cancellationToken = default);

    Task<ModelGovernanceWorkflowPreview> GetWorkflowPreviewAsync(
        CancellationToken cancellationToken = default);

    Task<ModelVersionCreationFeedback> CreateVersionAsync(
        CreateModelVersionWorkspaceRequest request,
        CancellationToken cancellationToken = default);

    Task<CommandFeedback> SubmitForApprovalAsync(
        Guid modelId,
        long expectedRowVersion,
        string comment,
        Guid commandId,
        CancellationToken cancellationToken = default);

    Task<CommandFeedback> ApproveAsync(
        Guid modelId,
        long expectedRowVersion,
        string comment,
        Guid commandId,
        CancellationToken cancellationToken = default);

    Task<CommandFeedback> RejectAsync(
        Guid modelId,
        long expectedRowVersion,
        string comment,
        Guid commandId,
        CancellationToken cancellationToken = default);

    Task<CommandFeedback> ReturnAsync(
        Guid modelId,
        long expectedRowVersion,
        string comment,
        Guid commandId,
        CancellationToken cancellationToken = default);
}

public interface IStage12OperationsGateway
{
    Task<OperationHealthSnapshot> GetHealthAsync(
        CancellationToken cancellationToken = default);

    Task<OperationEventPage> SearchEventsAsync(
        OperationEventSearch search,
        CancellationToken cancellationToken = default);

    Task<OperationEventDetails?> GetEventAsync(
        Guid eventId,
        CancellationToken cancellationToken = default);

    Task<CommandFeedback> RequeueDeadLetterAsync(
        Guid eventId,
        string comment,
        Guid commandId,
        CancellationToken cancellationToken = default);

    Task<CommandFeedback> ReplayHandlerAsync(
        Guid eventId,
        string handlerCode,
        string comment,
        Guid commandId,
        CancellationToken cancellationToken = default);

    Task<CommandFeedback> IgnoreEventAsync(
        Guid eventId,
        string comment,
        Guid commandId,
        CancellationToken cancellationToken = default);
    Task<ExecutionRemediationAssessment>GetRemediationAssessmentAsync(
        Guid eventId,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default);
    Task<CommandFeedback> ReleaseExpiredLeaseAsync(
        Guid eventId,
        string comment,
        Guid commandId,
        CancellationToken cancellationToken = default);
}

public interface IStage12RealtimeCoordinator : IAsyncDisposable
{
    event Func<Stage12RealtimeSignal, Task>? SignalReceived;

    Task StartAsync(
        CancellationToken cancellationToken = default);

    Task JoinProjectAsync(
        string projectCode,
        CancellationToken cancellationToken = default);

    Task JoinCurrentWorkflowRoleAsync(
        CancellationToken cancellationToken = default);
}

public sealed record Stage12RealtimeSignal(
    string EventName,
    string? ProjectCode,
    int? TaskId,
    Guid? CorrelationId);
