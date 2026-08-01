using SmartHouse.Modules.Security.Authentication.Notifications.Dtos;
using SmartHouse.Pages.Project_Notification.Dtos;

namespace SmartHouse.Modules.Security.Authentication.Notifications.Interface
{
    public interface IProjectNotificationService
    {
        Task<IReadOnlyList<NotificationCategoryDto>> GetActiveCategoriesAsync(CancellationToken cancellationToken = default);
        Task<IReadOnlyList<NotificationTargetScopeDto>> GetActiveTargetScopesAsync(CancellationToken cancellationToken = default);
        Task<IReadOnlyList<NotificationDeliveryChannelDto>> GetActiveDeliveryChannelsAsync(CancellationToken cancellationToken = default);
        Task<IReadOnlyList<NotificationTokenDto>> GetActiveTokensAsync(CancellationToken cancellationToken = default);
        Task<IReadOnlyList<ProjectNotificationLookupDto>> GetProjectsAsync(CancellationToken cancellationToken = default);
        Task<IReadOnlyList<ProjectNotificationLookupDto>> GetTasksByProjectAsync(string projectId,CancellationToken cancellationToken = default);
        Task<IReadOnlyList<ProjectNotificationLookupDto>> GetResourcesAsync(CancellationToken cancellationToken = default);
        Task<IReadOnlyList<ProjectNotificationLookupDto>> GetResourcesByProjectAsync(string projectId,CancellationToken cancellationToken = default);
        Task<IReadOnlyList<ProjectNotificationLookupDto>> GetResourcesByTaskAsync(string taskId,CancellationToken cancellationToken = default);
        Task<ProjectNotificationCreateResult> CreateNotificationAsync(ProjectNotificationCreateRequest request,CancellationToken cancellationToken = default);
        Task<IReadOnlyList<ProjectNotificationListItem>> GetNotificationHistoryAsync(CancellationToken cancellationToken = default);
        Task<IReadOnlyList<ProjectNotificationListItem>> GetVisibleNotificationsForCurrentResourceAsync(CancellationToken cancellationToken = default);
        Task<ProjectNotificationDetailDto?> GetNotificationDetailAsync(string notificationId,CancellationToken cancellationToken = default);
        Task MarkAsReadAsync(ProjectNotificationReadRequest request,CancellationToken cancellationToken = default);
        Task DismissAsync(ProjectNotificationReadRequest request,CancellationToken cancellationToken = default);
        Task<NotificationCenterView> GetNotificationCenterViewAsync(string? searchText = null,bool unreadOnly = false,CancellationToken cancellationToken = default);
        Task<IReadOnlyList<NotificationResourceDashboardItem>> GetNotificationResourceDashboardAsync(string? searchText = null,CancellationToken cancellationToken = default);
        Task<IReadOnlyList<NotificationInboxItem>> GetNotificationInboxAsync(string? searchText = null,bool unreadOnly = false,CancellationToken cancellationToken = default);
        Task<IReadOnlyList<NotificationInboxItem>> GetResourceMailboxItemsAsync(string mailbox,string? searchText = null,bool unreadOnly = false,CancellationToken cancellationToken = default);
        Task<NotificationMessageSendResult> CreateResourceMessageAsync(NotificationMessageCreateRequest request,CancellationToken cancellationToken = default);
        Task MarkMessageAsReadAsync(string messageId,CancellationToken cancellationToken = default);
        Task MoveMessageToFolderAsync(string messageId,string folderCode,CancellationToken cancellationToken = default);
        Task<ProjectNotificationDetailDto?> GetMessageDetailAsync(string messageId,CancellationToken cancellationToken = default);
        Task<IReadOnlyList<NotificationConversationThreadItem>> GetConversationThreadAsync(string conversationId,CancellationToken cancellationToken = default);
        Task<IReadOnlyList<NotificationInboxItem>> GetResourceMailboxItemsByResourceIdAsync(string resourceId,string mailbox,string? searchText = null,bool unreadOnly = false,CancellationToken cancellationToken = default);
        Task<ProjectNotificationDetailDto?> GetMessageDetailByResourceIdAsync(string messageId,string resourceId,CancellationToken cancellationToken = default);
        Task<IReadOnlyList<NotificationConversationThreadItem>> GetConversationThreadByResourceIdAsync(string conversationId,string resourceId,CancellationToken cancellationToken = default);
        Task DispatchNotificationChannelsAsync(string notificationId,CancellationToken cancellationToken = default);
        Task DispatchResourceMessageChannelsAsync(string messageId,CancellationToken cancellationToken = default);
        Task CleanupExpiredNotificationsAsync(CancellationToken cancellationToken = default);
    }
}
