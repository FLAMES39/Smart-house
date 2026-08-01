using SmartHouse.Pages.Progresstracking.Milestones.Dtos;
using SmartHouse.Pages.Progresstracking.Milestones.Models;

namespace SmartHouse.Pages.Progresstracking.Milestones.Interfaces
{
    public interface IMilestoneRepository
    {
        Task<MilestoneDashboardModel> GetDashboardAsync(
    string? projectId,
    bool includeAllProjects,
    CancellationToken cancellationToken = default);

        Task<IReadOnlyList<ProjectMilestoneModel>> GetMilestonesAsync(
            string? projectId,
            bool includeAllProjects,
            CancellationToken cancellationToken = default);
        Task<IReadOnlyList<AvailableMilestoneTaskModel>> GetAvailableTasksForMilestoneAsync(
    string projectId,
    string milestoneCode,
    CancellationToken cancellationToken = default);
        Task<ProjectMilestoneModel?> GetMilestoneAsync(
            string projectId,
            string milestoneCode,
            CancellationToken cancellationToken = default);

        Task<IReadOnlyList<MilestoneTaskModel>> GetMilestoneTasksAsync(
            string projectId,
            string milestoneCode,
            CancellationToken cancellationToken = default);

        Task<IReadOnlyList<MilestoneHistoryModel>> GetMilestoneHistoryAsync(
            string projectId,
            string milestoneCode,
            CancellationToken cancellationToken = default);

        Task<bool> MilestoneExistsAsync(
            string projectId,
            string milestoneCode,
            CancellationToken cancellationToken = default);

        Task<bool> TaskExistsAsync(
            string projectId,
            string taskId,
            CancellationToken cancellationToken = default);

        Task<bool> IsTaskLinkedAsync(
            string projectId,
            string milestoneCode,
            string taskId,
            CancellationToken cancellationToken = default);

        Task<string> GenerateNextMilestoneCodeAsync(
            string projectId,
            CancellationToken cancellationToken = default);

        Task<int> CreateMilestoneAsync(
            CreateMilestoneRequest request,
            string milestoneCode,
            CancellationToken cancellationToken = default);

        Task<int> UpdateMilestoneAsync(
            UpdateMilestoneRequest request,
            CancellationToken cancellationToken = default);

        Task<int> LinkTaskAsync(
            LinkMilestoneTaskRequest request,
            CancellationToken cancellationToken = default);

        Task<int> RemoveLinkedTaskAsync(
            string projectId,
            string milestoneCode,
            string taskId,
            string removedByUserId,
            string removalReason,
            CancellationToken cancellationToken = default);

        Task<int> CompleteMilestoneAsync(
            CompleteMilestoneRequest request,
            CancellationToken cancellationToken = default);

        Task<int> ReopenMilestoneAsync(
            ReopenMilestoneRequest request,
            CancellationToken cancellationToken = default);

        Task<int> RefreshMilestoneComputedValuesAsync(
            string projectId,
            string milestoneCode,
            CancellationToken cancellationToken = default);

        Task<int> InsertHistoryAsync(
            MilestoneHistoryModel history,
            CancellationToken cancellationToken = default);
    }
}
