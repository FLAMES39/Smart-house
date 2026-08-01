using static SmartHouse.Pages.Projectinitialization.Resources.Dtos.ResourceAllocationLifecycleDtos;

namespace SmartHouse.Pages.Projectinitialization.Resources.Interfaces
{
    public interface IResourceAllocationLifecycleService
    {
        Task<IReadOnlyList<AllocationSnapshot>> GetActiveAllocationsForTaskAsync(
    int projectCode,
    int taskId,
    CancellationToken cancellationToken = default);

        Task<IReadOnlyList<AllocationResourceOption>> GetReplacementResourceOptionsAsync(
            int projectCode,
            int currentResourceId,
            CancellationToken cancellationToken = default);

        Task<AllocationLifecycleResult> SubmitDeactivateAllocationAsync(
            AllocationLifecycleSubmitRequest request,
            CancellationToken cancellationToken = default);

        Task<AllocationLifecycleResult> SubmitReassignAllocationAsync(
            AllocationLifecycleSubmitRequest request,
            CancellationToken cancellationToken = default);

        Task<IReadOnlyList<AllocationRequestRow>> GetPendingRequestsForCurrentApproverAsync(
            CancellationToken cancellationToken = default);

        Task<IReadOnlyList<AllocationRequestRow>> GetRequestsAsync(
            CancellationToken cancellationToken = default);

        Task<AllocationRequestRow?> GetReviewAsync(
            string requestNo,
            int resourceId,
            CancellationToken cancellationToken = default);

        Task ApproveAsync(
            AllocationLifecycleDecision decision,
            CancellationToken cancellationToken = default);

        Task RejectAsync(
            AllocationLifecycleDecision decision,
            CancellationToken cancellationToken = default);

        Task<IReadOnlyList<AllocationHistoryRow>> GetHistoryAsync(
            int projectCode,
            int? taskId = null,
            int? resourceId = null,
            CancellationToken cancellationToken = default);
    }
}
