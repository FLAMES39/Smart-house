using static SmartHouse.Pages.Projectinitialization.Tasks.Dtos.TaskBreakdownDtos;

namespace SmartHouse.Pages.Projectinitialization.Tasks.Interfaces
{
    public interface ITaskBreakdownService
    {
        Task<IReadOnlyList<MyAssignedTaskItem>> GetMyAssignedTasksAsync(CancellationToken cancellationToken = default);
        Task<string> SubmitBreakdownRequestAsync(SubmitTaskBreakdownRequestInput input,CancellationToken cancellationToken = default);
        Task<IReadOnlyList<TaskBreakdownRequestListItem>> GetRequestsAsync(CancellationToken cancellationToken = default);
        Task<IReadOnlyList<TaskBreakdownRequestListItem>> GetPendingRequestsForCurrentApproverAsync(CancellationToken cancellationToken = default);
        Task<TaskBreakdownRequestReview?> GetRequestReviewAsync(string requestNo,CancellationToken cancellationToken = default);
        Task ApproveAsync(TaskBreakdownDecisionInput input,CancellationToken cancellationToken = default);
        Task RejectAsync(TaskBreakdownDecisionInput input,CancellationToken cancellationToken = default);
    }
}
