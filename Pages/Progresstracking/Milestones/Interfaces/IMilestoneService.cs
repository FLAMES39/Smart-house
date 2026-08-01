using SmartHouse.Pages.Progresstracking.Milestones.Dtos;
using SmartHouse.Pages.Progresstracking.Milestones.Models;

namespace SmartHouse.Pages.Progresstracking.Milestones.Interfaces
{
    public interface IMilestoneService
    {
        Task<MilestoneControlCenterModel> GetControlCenterAsync(
    string? selectedMilestoneCode = null,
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
        Task<IReadOnlyList<AvailableMilestoneTaskModel>> GetAvailableTasksForMilestoneAsync(
    string projectId,
    string milestoneCode,
    CancellationToken cancellationToken = default);
        Task<MilestoneOperationResult> CreateMilestoneAsync(
            CreateMilestoneRequest request,
            CancellationToken cancellationToken = default);

        Task<MilestoneOperationResult> UpdateMilestoneAsync(
            UpdateMilestoneRequest request,
            CancellationToken cancellationToken = default);

        Task<MilestoneOperationResult> LinkTaskAsync(
            LinkMilestoneTaskRequest request,
            CancellationToken cancellationToken = default);

        Task<MilestoneOperationResult> RemoveLinkedTaskAsync(
            string projectId,
            string milestoneCode,
            string taskId,
            string removedByUserId,
            string removalReason,
            CancellationToken cancellationToken = default);

        Task<MilestoneOperationResult> CompleteMilestoneAsync(
            CompleteMilestoneRequest request,
            CancellationToken cancellationToken = default);

        Task<MilestoneOperationResult> ReopenMilestoneAsync(
            ReopenMilestoneRequest request,
            CancellationToken cancellationToken = default);

        Task<MilestoneOperationResult> RefreshMilestoneHealthAsync(
            string projectId,
            string milestoneCode,
            CancellationToken cancellationToken = default);
    }
}
