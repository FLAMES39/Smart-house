using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.SignalR.Client;
using MudBlazor;
using SmartHouse.Modules.Execution.Integration.Interfaces;
using SmartHouse.Modules.Security.Authentication.Notifications.Dtos;
using SmartHouse.Modules.Security.Authentication.Notifications.Hub;
using SmartHouse.Modules.Security.Authentication.Notifications.Interface;
using SmartHouse.Modules.Security.Authorization.Rights.Models;
using SmartHouse.Modules.Security.Identity.Claims;
using SmartHouse.Pages.Project_Notification.Dtos;
using Syncfusion.Blazor.RichTextEditor;
using Syncfusion.Blazor.SplitButtons;
using SmartHouse.Modules.Execution.Integration.Constants;
using SmartHouse.Modules.Execution.Integration.Models;
namespace SmartHouse.Pages.Project_Notification.Pages;

public partial class NotificationCenter : ComponentBase, IAsyncDisposable
{
    [Inject] private NavigationManager NavigationManager { get; set; } = default!;
    [Inject] private IProjectNotificationService NotificationService { get; set; } = default!;
    [Inject] private ICurrentUserService CurrentUserService { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;
    [Inject] private ILogger<NotificationCenter> Logger { get; set; } = default!;
    [Inject] private IDialogService DialogService { get; set; } = default!;
    protected string InboxFilterMode { get; set; } = "All";
    protected string DateFilterMode { get; set; } = "All";
    protected string SortMode { get; set; } = "Newest on top";
    protected bool IsLoading { get; set; } = true;
    protected string? ErrorMessage { get; set; }
    protected string SearchText { get; set; } = string.Empty;
    protected string ResourceSearchText { get; set; } = string.Empty;
    protected bool UnreadOnly { get; set; }
    protected bool IsResourcePanelExpanded { get; set; } = true;
    protected bool IsNotificationAdmin { get; set; }
    protected bool IsResourceMode => !IsNotificationAdmin;
    protected string SelectedMailbox { get; set; } = "Inbox";
    protected NotificationResourceDashboardItem? CurrentResourceProfile { get; set; }
    protected string ResourcePaneSize => IsResourcePanelExpanded ? "380px" : "64px";
    protected NotificationCenterView CenterView { get; set; } = new();
    protected ProjectNotificationDetailDto? SelectedNotification { get; set; }
    protected NotificationInboxItem? SelectedInboxItem { get; set; }
    protected NotificationResourceDashboardItem? SelectedResource { get; set; }
    protected bool IsInlineReplyOpen { get; set; }
    protected bool IsInlineForwardOpen { get; set; }
    protected string InlineReplyBodyHtml { get; set; } = string.Empty;
    protected string InlineReplyMode { get; set; } = "Reply";
    protected List<NotificationInboxItem> InboxItems { get; set; } = new();
    protected List<NotificationResourceDashboardItem> Resources { get; set; } = new();
    protected Dictionary<string, int> MailboxCounts { get; set; } = new();
    protected List<NotificationConversationThreadItem> ConversationThread { get; set; } = new();
    protected NotificationConversationThreadItem? RootThreadMessage { get; set; }
    private HubConnection? NotificationHubConnection;
    protected bool IsAdminViewingSpecificResource =>IsNotificationAdmin && SelectedResource is not null;
    protected List<NotificationResourceDashboardItem> FilteredResources =>
        string.IsNullOrWhiteSpace(ResourceSearchText)
            ? Resources
            : Resources
                .Where(x =>
                    x.ResourceName.Contains(ResourceSearchText, StringComparison.OrdinalIgnoreCase) ||
                    x.Email.Contains(ResourceSearchText, StringComparison.OrdinalIgnoreCase) ||
                    x.ResourceId.ToString().Contains(ResourceSearchText, StringComparison.OrdinalIgnoreCase))
                .ToList();

    protected int UnreadCount => InboxItems.Count(x => !x.IsRead);
    protected readonly List<ToolbarItemModel> InlineEditorToolbarItems =
[
    new() { Command = ToolbarCommand.Bold },
    new() { Command = ToolbarCommand.Italic },
    new() { Command = ToolbarCommand.Underline },
    new() { Command = ToolbarCommand.Separator },

    new() { Command = ToolbarCommand.FontName },
    new() { Command = ToolbarCommand.FontSize },
    new() { Command = ToolbarCommand.FontColor },
    new() { Command = ToolbarCommand.BackgroundColor },
    new() { Command = ToolbarCommand.Separator },

    new() { Command = ToolbarCommand.Formats },
    new() { Command = ToolbarCommand.Alignments },
    new() { Command = ToolbarCommand.OrderedList },
    new() { Command = ToolbarCommand.UnorderedList },
    new() { Command = ToolbarCommand.Separator },

    new() { Command = ToolbarCommand.CreateLink },
    new() { Command = ToolbarCommand.Image },
    new() { Command = ToolbarCommand.SourceCode },
    new() { Command = ToolbarCommand.Undo },
    new() { Command = ToolbarCommand.Redo }
];
    protected string UnreadFilterButtonCss =>
        UnreadOnly
            ? "notification-filter-button active"
            : "notification-filter-button";

    //protected override async Task OnInitializedAsync()
    //{
    //    await LoadAsync();
    //}
    [Inject]
    protected IExecutionRealtimeClient ExecutionRealtimeClient{get;set;} = default!;
    protected override async Task OnInitializedAsync()
    {
        var currentUser = await CurrentUserService.GetCurrentUserAsync();
        if (!currentUser.IsAuthenticated || !currentUser.HasUser)
        {
            IsLoading = false;
            return;
        }
        IsNotificationAdmin = await UserHasNotificationAdminRightAsync();
        await LoadAsync();

        // Keep the existing hub.
        await ConnectNotificationHubAsync();

        // Add the Stage 8 secure execution subscription.
        ExecutionRealtimeClient.UpdateReceived -= OnExecutionRealtimeUpdateAsync;

        ExecutionRealtimeClient.UpdateReceived += OnExecutionRealtimeUpdateAsync;

        await ExecutionRealtimeClient.JoinCurrentResourceAsync();
        //await LoadAsync();
        //await ConnectNotificationHubAsync();
    }
    private async Task OnExecutionRealtimeUpdateAsync(ExecutionRealtimeUpdate update)
    {
        if (update.Topic !=
            ExecutionRealtimeEventNames
                .ExecutionNotificationCreated)
        {
            return;
        }

        await InvokeAsync(async () =>
        {
            await ReloadInboxOnlyAsync();
            await LoadMailboxCountsAsync();

            StateHasChanged();
        });
    }
    public async ValueTask DisposeAsync()
    {
        ExecutionRealtimeClient.UpdateReceived -= OnExecutionRealtimeUpdateAsync;
        if (NotificationHubConnection is not null)
        {
            if (!string.IsNullOrWhiteSpace(CenterView.CurrentUserResourceId))
            {
                try
                {
                    await NotificationHubConnection.InvokeAsync(
                        "LeaveResourceGroup",
                        CenterView.CurrentUserResourceId);
                }
                catch
                {
                    // Ignore disconnect-time errors.
                }
            }

            await NotificationHubConnection.DisposeAsync();
        }
    }
    private async Task ConnectNotificationHubAsync()
    {
        if (IsNotificationAdmin)
            return;

        if (string.IsNullOrWhiteSpace(CenterView.CurrentUserResourceId))
            return;

        NotificationHubConnection = new HubConnectionBuilder()
            .WithUrl(NavigationManager.ToAbsoluteUri("/notification-center-hub"))
            .WithAutomaticReconnect()
            .Build();

        NotificationHubConnection.On<NotificationCenterRealtimeEvent>(
            "ReceiveNotificationCenterUpdate",
            async update =>
            {
                await InvokeAsync(async () =>
                {
                    if (string.Equals(update.EventType, "MSG_CREATED", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(update.EventType, "MSG_SENT", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(update.EventType, "NTF_CREATED", StringComparison.OrdinalIgnoreCase))
                    {
                        await ReloadInboxOnlyAsync();
                        await LoadMailboxCountsAsync();

                        Snackbar.Add("New notification received.", Severity.Info);

                        StateHasChanged();
                    }
                });
            });

        await NotificationHubConnection.StartAsync();

        await NotificationHubConnection.InvokeAsync(
            "JoinResourceGroup",
            CenterView.CurrentUserResourceId);
    }
    private async Task<bool> UserHasNotificationAdminRightAsync()
    {
        return await _permissionHelper.HasPermissionAsync("notificationsdisplay", UserAccessRight.Approve);
    }
    protected async Task OnSearchInputAsync(Syncfusion.Blazor.Inputs.InputEventArgs args)
    {
        SearchText = args?.Value?.ToString() ?? string.Empty;

        if (IsNotificationAdmin)
        {
            CenterView = await NotificationService.GetNotificationCenterViewAsync(SearchText, UnreadOnly);
            Resources = CenterView.Resources;
            InboxItems = CenterView.InboxItems;
        }
        else
        {
            InboxItems = (await NotificationService.GetResourceMailboxItemsAsync(
                SelectedMailbox,
                SearchText,
                UnreadOnly)).ToList();
        }
        //Resources = CenterView.Resources;
        //InboxItems = CenterView.InboxItems;

        await InvokeAsync(StateHasChanged);
    }

    protected Task OnResourceSearchInputAsync(Syncfusion.Blazor.Inputs.InputEventArgs args)
    {
        ResourceSearchText = args?.Value?.ToString() ?? string.Empty;
        return InvokeAsync(StateHasChanged);
    }
    protected string? DisplayAttachmentName =>
    RootThreadMessage?.AttachmentName ?? SelectedNotification?.AttachmentName;

    protected string? DisplayAttachmentContentType =>
        RootThreadMessage?.AttachmentContentType ?? SelectedNotification?.AttachmentContentType;

    protected byte[]? DisplayAttachmentContent =>
        RootThreadMessage?.AttachmentContent ?? SelectedNotification?.AttachmentContent;
    protected async Task LoadAsync()
    {
        try
        {
            IsLoading = true;
            ErrorMessage = null;
            CenterView = await NotificationService.GetNotificationCenterViewAsync(
                SearchText,
                UnreadOnly);
            if (IsNotificationAdmin)
            {
                Resources = CenterView.Resources;
                InboxItems = CenterView.InboxItems;
            }
            else
            {
                Resources = CenterView.Resources
                    .Where(x => x.ResourceId.ToString() == CenterView.CurrentUserResourceId)
                    .ToList();

                CurrentResourceProfile = Resources.FirstOrDefault();

                InboxItems = (await NotificationService.GetResourceMailboxItemsAsync(
                    SelectedMailbox,
                    SearchText,
                    UnreadOnly)).ToList();
            }
            await LoadMailboxCountsAsync();
            //Resources = CenterView.Resources;
            //InboxItems = CenterView.InboxItems;
            //InboxItems = ApplyMailboxFilter(CenterView.InboxItems).ToList();
            SelectedNotification = null;
            SelectedInboxItem = null;
            ConversationThread.Clear();
            RootThreadMessage = null;
            IsInlineReplyOpen = false;
            IsInlineForwardOpen = false;
            InlineReplyBodyHtml = string.Empty;
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Failed to load notification center.");
            ErrorMessage = ex.InnerException is not null
                ? $"{ex.Message} | {ex.InnerException.Message}"
                : ex.Message;
        }
        finally
        {
            IsLoading = false;
        }
    }
    private IEnumerable<NotificationInboxItem> ApplyMailboxFilter(IEnumerable<NotificationInboxItem> source)
    {
        return SelectedMailbox switch
        {
            "Inbox" => source,
            "Sent" => source.Where(x => string.Equals(x.CreatedBy, "admin", StringComparison.OrdinalIgnoreCase)),
            "Draft" => Enumerable.Empty<NotificationInboxItem>(),
            "Deleted" => Enumerable.Empty<NotificationInboxItem>(),
            "Junk" => Enumerable.Empty<NotificationInboxItem>(),
            _ => source
        };
    }
    protected async Task RefreshAsync()
    {
        await LoadAsync();
    }

    protected async Task OnSearchChangedAsync(string value)
    {
        SearchText = value ?? string.Empty;

        CenterView = await NotificationService.GetNotificationCenterViewAsync(
            SearchText,
            UnreadOnly);

        Resources = CenterView.Resources;
        InboxItems = CenterView.InboxItems;
    }

    protected Task OnResourceSearchChangedAsync(string value)
    {
        ResourceSearchText = value ?? string.Empty;
        return InvokeAsync(StateHasChanged);
    }

    protected async Task ToggleUnreadFilterAsync()
    {
        UnreadOnly = !UnreadOnly;
        if (IsNotificationAdmin)
        {
            InboxItems = (await NotificationService.GetNotificationInboxAsync(
                SearchText,
                UnreadOnly)).ToList();
        }
        else
        {
            InboxItems = (await NotificationService.GetResourceMailboxItemsAsync(
                SelectedMailbox,
                SearchText,
                UnreadOnly)).ToList();
        }
    }

    protected Task ToggleResourcePanelAsync()
    {
        IsResourcePanelExpanded = !IsResourcePanelExpanded;
        return InvokeAsync(StateHasChanged);
    }

    protected async Task SelectNotificationAsync(NotificationInboxItem item)
    {
        try
        {
            SelectedInboxItem = item;

            if (item.NotificationId.StartsWith("MSG", StringComparison.OrdinalIgnoreCase))
            {
                if (IsNotificationAdmin && SelectedResource is not null)
                {
                    SelectedNotification = await NotificationService.GetMessageDetailByResourceIdAsync(
                        item.NotificationId,
                        SelectedResource.ResourceId.ToString());
                }
                else
                {
                    SelectedNotification = await NotificationService.GetMessageDetailAsync(
                        item.NotificationId);
                }
            }
            else
            {
                SelectedNotification = await NotificationService.GetNotificationDetailAsync(
                    item.NotificationId);
            }

            if (SelectedNotification is null)
            {
                Snackbar.Add("The selected item could not be found.", Severity.Warning);
                return;
            }

            item.IsRead = true;
            ConversationThread.Clear();
            RootThreadMessage = null;

            IsInlineReplyOpen = false;
            IsInlineForwardOpen = false;
            InlineReplyBodyHtml = string.Empty;

            if (SelectedNotification.NotificationId.StartsWith("MSG", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(SelectedNotification.ConversationId))
            {
                if (IsNotificationAdmin && SelectedResource is not null)
                {
                    ConversationThread = (await NotificationService.GetConversationThreadByResourceIdAsync(
                        SelectedNotification.ConversationId,
                        SelectedResource.ResourceId.ToString())).ToList();
                }
                else
                {
                    ConversationThread = (await NotificationService.GetConversationThreadAsync(
                        SelectedNotification.ConversationId)).ToList();
                }

                RootThreadMessage = ConversationThread
                    .OrderBy(x => x.CreatedDate)
                    .FirstOrDefault();
            }
            await InvokeAsync(StateHasChanged);
        }
        catch (Exception ex)
        {
            Logger.LogError(
                ex,
                "Failed to open notification detail. NotificationId: {NotificationId}",
                item.NotificationId);

            Snackbar.Add("Failed to open notification.", Severity.Error);
        }
    }
    protected async Task SelectResourceAsync(NotificationResourceDashboardItem resource)
    {
        SelectedResource = resource;
        SelectedMailbox = NotificationMailboxFolders.Inbox;

        SelectedNotification = null;
        SelectedInboxItem = null;
        ConversationThread.Clear();
        RootThreadMessage = null;
        IsInlineReplyOpen = false;
        IsInlineForwardOpen = false;
        InlineReplyBodyHtml = string.Empty;

        if (IsNotificationAdmin)
        {
            InboxItems = (await NotificationService.GetResourceMailboxItemsByResourceIdAsync(
                resource.ResourceId.ToString(),
                SelectedMailbox,
                SearchText,
                UnreadOnly)).ToList();
        }

        await InvokeAsync(StateHasChanged);
    }

    protected async Task OpenCreateNotificationAsync()
    {
        var parameters = new DialogParameters
        {
            ["SelectedResourceId"] = SelectedResource is not null
                ? SelectedResource.ResourceId.ToString()
                : null
        };

        var options = new DialogOptions
        {
            MaxWidth = MaxWidth.Medium,
            FullWidth = true,
            CloseOnEscapeKey = false,
            BackdropClick = false
        };

        var dialog = await DialogService.ShowAsync<CreateProjectNotificationDialog>(
            "",
            parameters,
            options);

        var result = await dialog.Result;

        if (!result.Canceled)
        {
            if (IsNotificationAdmin && SelectedResource is not null)
            {
                InboxItems = (await NotificationService.GetResourceMailboxItemsByResourceIdAsync(
                    SelectedResource.ResourceId.ToString(),
                    SelectedMailbox,
                    SearchText,
                    UnreadOnly)).ToList();
            }
            else
            {
                await LoadAsync();
            }

            Snackbar.Add("Notification created successfully.", Severity.Success);
        }
    }
    protected Task EditSelectedNotificationAsync()
    {
        if (SelectedNotification is null)
            return Task.CompletedTask;

        Snackbar.Add("Edit notification will be implemented next.", Severity.Info);
        return Task.CompletedTask;
    }

    protected async Task DismissSelectedNotificationAsync()
    {
        if (SelectedNotification is null)
            return;

        try
        {
            var selectedId = SelectedNotification.NotificationId;

            if (selectedId.StartsWith("MSG", StringComparison.OrdinalIgnoreCase))
            {
                await NotificationService.MoveMessageToFolderAsync(
                    selectedId,
                    NotificationMailboxFolders.Deleted);
            }
            else
            {
                var currentUser = await CurrentUserService.GetCurrentUserAsync();

                if (!int.TryParse(currentUser.UserId, out var resourceId))
                {
                    Snackbar.Add("Current user is not linked to a resource.", Severity.Warning);
                    return;
                }

                await NotificationService.DismissAsync(
                    new ProjectNotificationReadRequest
                    {
                        NotificationId = selectedId,
                        ResourceId = resourceId
                    });
            }

            InboxItems.RemoveAll(x => x.NotificationId == selectedId);

            SelectedNotification = null;
            SelectedInboxItem = null;

            Snackbar.Add("Item moved to Deleted.", Severity.Success);

            await InvokeAsync(StateHasChanged);
        }
        catch (Exception ex)
        {
            Logger.LogError(
                ex,
                "Failed to dismiss selected item. NotificationId: {NotificationId}",
                SelectedNotification?.NotificationId);

            Snackbar.Add("Failed to delete the selected item.", Severity.Error);
        }
    }

    protected Task MarkSelectedAsUnreadAsync()
    {
        Snackbar.Add("Mark as unread will be added after unread-state service method is created.", Severity.Info);
        return Task.CompletedTask;
    }

    //protected Task OpenAttachmentAsync()
    //{
    //    if (SelectedNotification is null ||
    //        string.IsNullOrWhiteSpace(SelectedNotification.AttachmentName))
    //    {
    //        return Task.CompletedTask;
    //    }

    //    Snackbar.Add("PDF attachment viewer dialog will be connected next.", Severity.Info);
    //    return Task.CompletedTask;
    //}
    protected async Task OpenAttachmentAsync()
    {
        if (SelectedNotification is null)
            return;

        if (DisplayAttachmentContent is null || DisplayAttachmentContent.Length == 0)
        {
            Snackbar.Add("No attachment content found.", Severity.Warning);
            return;
        }

        if (!string.Equals(
                DisplayAttachmentContentType,
                "application/pdf",
                StringComparison.OrdinalIgnoreCase))
        {
            Snackbar.Add("Only PDF preview is supported here.", Severity.Warning);
            return;
        }

        var parameters = new DialogParameters
        {
            ["FileName"] = DisplayAttachmentName ?? "Attachment.pdf",
            ["ContentType"] = DisplayAttachmentContentType ?? "application/pdf",
            ["Content"] = DisplayAttachmentContent
        };

        var options = new DialogOptions
        {
            MaxWidth = MaxWidth.Large,
            FullWidth = true,
            CloseOnEscapeKey = true,
            BackdropClick = false
        };

        await DialogService.ShowAsync<NotificationAttachmentViewerDialog>(
            "",
            parameters,
            options);
    }
    protected string GetInboxCardCss(NotificationInboxItem item)
    {
        var css = item.IsRead
            ? "notification-message-card read"
            : "notification-message-card unread";

        if (SelectedInboxItem?.NotificationId == item.NotificationId)
            css += " selected";

        return css;
    }

    protected string GetResourceCardCss(NotificationResourceDashboardItem item)
    {
        var css = "resource-list-card";

        if (SelectedResource?.ResourceId == item.ResourceId)
            css += " selected";

        return css;
    }

    protected string GetResourceAvatarCss(NotificationResourceDashboardItem item)
    {
        var css = "resource-avatar-button";

        if (SelectedResource?.ResourceId == item.ResourceId)
            css += " selected";

        return css;
    }
    protected async Task OnInboxFilterMenuSelectedAsync(MenuEventArgs args)
    {
        InboxFilterMode = args.Item.Text;

        UnreadOnly = string.Equals(
            InboxFilterMode,
            "Unread",
            StringComparison.OrdinalIgnoreCase);

        await ReloadInboxOnlyAsync();
    }

    protected async Task OnDateFilterMenuSelectedAsync(MenuEventArgs args)
    {
        DateFilterMode = args.Item.Text;
        await ApplyLocalInboxFiltersAsync();
    }

    protected async Task OnSortMenuSelectedAsync(MenuEventArgs args)
    {
        SortMode = args.Item.Text;
        await ApplyLocalInboxFiltersAsync();
    }

    private async Task ReloadInboxOnlyAsync()
    {
        InboxItems = IsNotificationAdmin
            ? (await NotificationService.GetNotificationInboxAsync(SearchText, UnreadOnly)).ToList()
            : (await NotificationService.GetResourceMailboxItemsAsync(SelectedMailbox, SearchText, UnreadOnly)).ToList();

        await ApplyLocalInboxFiltersAsync();
    }

    private Task ApplyLocalInboxFiltersAsync()
    {
        IEnumerable<NotificationInboxItem> query = InboxItems.ToList();

        if (UnreadOnly)
            query = query.Where(x => !x.IsRead);

        query = DateFilterMode switch
        {
            "Today" => query.Where(x => x.CreatedDate?.Date == DateTime.Today),
            "Yesterday" => query.Where(x => x.CreatedDate?.Date == DateTime.Today.AddDays(-1)),
            "Last week" => query.Where(x => x.CreatedDate >= DateTime.Today.AddDays(-7)),
            "Last month" => query.Where(x => x.CreatedDate >= DateTime.Today.AddMonths(-1)),
            "Last year" => query.Where(x => x.CreatedDate >= DateTime.Today.AddYears(-1)),
            _ => query
        };

        query = SortMode switch
        {
            "Date" => query.OrderByDescending(x => x.CreatedDate),
            "From" => query.OrderBy(x => x.CreatedBy),
            "Category" => query.OrderBy(x => x.CategoryName),
            "Subject" => query.OrderBy(x => x.Subject),
            "Oldest on top" => query.OrderBy(x => x.CreatedDate),
            _ => query.OrderByDescending(x => x.CreatedDate)
        };

        InboxItems = query.ToList();

        return InvokeAsync(StateHasChanged);
    }
    protected static string GetInitials(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "?";

        var parts = name
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Take(2)
            .ToArray();

        return parts.Length switch
        {
            0 => "?",
            1 => parts[0][0].ToString().ToUpperInvariant(),
            _ => $"{parts[0][0]}{parts[1][0]}".ToUpperInvariant()
        };
    }

    protected static string ShortenName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "-";

        return name.Length <= 12 ? name : $"{name[..12]}...";
    }

    protected static string GetLastSubject(NotificationResourceDashboardItem item)
    {
        return string.IsNullOrWhiteSpace(item.LastSubject)
            ? "No notification sent yet"
            : item.LastSubject;
    }

    protected static string FormatDate(DateTime? value)
    {
        return value.HasValue
            ? value.Value.ToString("dd/MM/yyyy HH:mm")
            : "-";
    }

    protected static string GetResourceImageSource(NotificationResourceDashboardItem resource)
    {
        if (!resource.HasPicture)
            return string.Empty;

        var contentType = string.IsNullOrWhiteSpace(resource.PictureContentType)
            ? "image/png"
            : resource.PictureContentType;

        return $"data:{contentType};base64,{Convert.ToBase64String(resource.Picture!)}";
    }
    protected static string GetAttachmentExtension(string? fileName, string? contentType)
    {
        var extension = Path.GetExtension(fileName ?? string.Empty)
            .Replace(".", string.Empty)
            .Trim()
            .ToUpperInvariant();

        if (!string.IsNullOrWhiteSpace(extension))
            return extension;

        if (string.Equals(contentType, "application/pdf", StringComparison.OrdinalIgnoreCase))
            return "PDF";

        if (string.Equals(contentType, "application/vnd.openxmlformats-officedocument.wordprocessingml.document", StringComparison.OrdinalIgnoreCase))
            return "DOCX";

        if (string.Equals(contentType, "application/msword", StringComparison.OrdinalIgnoreCase))
            return "DOC";

        if (string.Equals(contentType, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", StringComparison.OrdinalIgnoreCase))
            return "XLSX";

        if (string.Equals(contentType, "application/vnd.ms-excel", StringComparison.OrdinalIgnoreCase))
            return "XLS";

        if (contentType?.StartsWith("image/", StringComparison.OrdinalIgnoreCase) == true)
            return "IMG";

        return "FILE";
    }

    protected static string GetAttachmentIcon(string? fileName, string? contentType)
    {
        var extension = GetAttachmentExtension(fileName, contentType);

        return extension switch
        {
            "PDF" => "fa-solid fa-file-pdf",
            "DOC" or "DOCX" => "fa-solid fa-file-word",
            "XLS" or "XLSX" => "fa-solid fa-file-excel",
            "PNG" or "JPG" or "JPEG" or "IMG" => "fa-solid fa-file-image",
            _ => "fa-solid fa-file-lines"
        };
    }

    protected static string GetAttachmentIconCss(string? fileName, string? contentType)
    {
        var extension = GetAttachmentExtension(fileName, contentType);

        return extension switch
        {
            "PDF" => "attachment-file-icon attachment-file-pdf",
            "DOC" or "DOCX" => "attachment-file-icon attachment-file-word",
            "XLS" or "XLSX" => "attachment-file-icon attachment-file-excel",
            "PNG" or "JPG" or "JPEG" or "IMG" => "attachment-file-icon attachment-file-image",
            _ => "attachment-file-icon attachment-file-generic"
        };
    }
    //protected async Task SelectMailboxAsync(string mailbox)
    //{
    //    SelectedMailbox = mailbox;

    //    InboxItems = (await NotificationService.GetResourceMailboxItemsAsync(
    //        SelectedMailbox,
    //        SearchText,
    //        UnreadOnly)).ToList();
    //    await LoadMailboxCountsAsync();
    //    SelectedNotification = null;
    //    SelectedInboxItem = null;
    //    ConversationThread.Clear();
    //    RootThreadMessage = null;
    //    IsInlineReplyOpen = false;
    //    IsInlineForwardOpen = false;
    //    InlineReplyBodyHtml = string.Empty;
    //    await InvokeAsync(StateHasChanged);
    //}
    protected async Task SelectMailboxAsync(string mailbox)
    {
        SelectedMailbox = mailbox;

        SelectedNotification = null;
        SelectedInboxItem = null;
        ConversationThread.Clear();
        RootThreadMessage = null;
        IsInlineReplyOpen = false;
        IsInlineForwardOpen = false;
        InlineReplyBodyHtml = string.Empty;

        if (IsNotificationAdmin && SelectedResource is not null)
        {
            InboxItems = (await NotificationService.GetResourceMailboxItemsByResourceIdAsync(
                SelectedResource.ResourceId.ToString(),
                SelectedMailbox,
                SearchText,
                UnreadOnly)).ToList();
        }
        else
        {
            InboxItems = (await NotificationService.GetResourceMailboxItemsAsync(
                SelectedMailbox,
                SearchText,
                UnreadOnly)).ToList();
        }

        await LoadMailboxCountsAsync();
        await InvokeAsync(StateHasChanged);
    }

    protected string GetMailboxCss(string mailbox)
    {
        return string.Equals(SelectedMailbox, mailbox, StringComparison.OrdinalIgnoreCase)
            ? "resource-mailbox-folder active"
            : "resource-mailbox-folder";
    }
    protected string GetResourceShellCss(NotificationResourceDashboardItem item)
    {
        return SelectedResource?.ResourceId == item.ResourceId
            ? "resource-card-shell selected"
            : "resource-card-shell";
    }
    protected int GetMailboxCount(string mailbox)
    {
        return MailboxCounts.TryGetValue(mailbox, out var count) ? count : 0;
    }

    protected async Task OpenComposeMessageAsync()
    {
        var options = new DialogOptions
        {
            MaxWidth = MaxWidth.Small,
            FullWidth = true,
            CloseOnEscapeKey = false,
            BackdropClick = false
        };

        var dialog = await DialogService.ShowAsync<CreateResourceMessageDialog>(
            "",
            new DialogParameters
            {
                ["Mode"] = "Compose"
            },
            options);

        var result = await dialog.Result;

        if (!result.Canceled)
            await LoadAsync();
    }

    private async Task LoadMailboxCountsAsync()
    {
        if (IsNotificationAdmin)
            return;

        var folders = new[]
        {
        NotificationMailboxFolders.Inbox,
        NotificationMailboxFolders.Sent,
        NotificationMailboxFolders.Draft,
        NotificationMailboxFolders.Deleted,
        NotificationMailboxFolders.Junk
    };

        MailboxCounts.Clear();

        foreach (var folder in folders)
        {
            var items = await NotificationService.GetResourceMailboxItemsAsync(
                folder,
                SearchText,
                unreadOnly: false);

            MailboxCounts[folder] = items.Count;
        }
    }
    protected bool IsSelectedDirectMessage =>SelectedNotification?.NotificationId?.StartsWith("MSG", StringComparison.OrdinalIgnoreCase) == true;

    protected bool IsSelectedSystemNotification =>SelectedNotification?.NotificationId?.StartsWith("NTF", StringComparison.OrdinalIgnoreCase) == true;

    protected bool IsSelectedOwnedByCurrentUser()
    {
        var currentUserId = CenterView.CurrentUserResourceId;

        if (string.IsNullOrWhiteSpace(currentUserId) || SelectedNotification is null)
            return false;

        return string.Equals(SelectedNotification.SenderResourceId, currentUserId, StringComparison.OrdinalIgnoreCase)
            || string.Equals(SelectedNotification.CreatedBy, currentUserId, StringComparison.OrdinalIgnoreCase);
    }

    protected bool IsWithin24Hours()
    {
        if (SelectedNotification?.CreatedDate is null)
            return false;

        return SelectedNotification.CreatedDate.Value >= DateTime.Now.AddHours(-24);
    }

    protected bool CanReplySelected()
    {
        if (SelectedNotification is null)
            return false;

        if (!IsSelectedDirectMessage)
            return false;

        if (IsSelectedOwnedByCurrentUser())
            return false;

        return true;
    }
    protected bool CanForwardSelected()
    {
        if (SelectedNotification is null)
            return false;
        return IsSelectedDirectMessage;
    }
    protected bool CanEditSelected()
    {
        if (SelectedNotification is null)
            return false;

        return IsWithin24Hours() &&
               (IsNotificationAdmin || IsSelectedOwnedByCurrentUser());
    }

    protected bool CanDeleteSelected()
    {
        if (SelectedNotification is null)
            return false;

        return IsWithin24Hours() &&
               (IsNotificationAdmin || IsSelectedOwnedByCurrentUser() || IsSelectedDirectMessage);
    }
    protected Task ReplySelectedMessageAsync()
    {
        if (!CanReplySelected())
        {
            Snackbar.Add("You cannot reply to this item.", Severity.Warning);
            return Task.CompletedTask;
        }

        IsInlineReplyOpen = true;
        IsInlineForwardOpen = false;
        InlineReplyMode = "Reply";
        InlineReplyBodyHtml = string.Empty;

        return InvokeAsync(StateHasChanged);
    }
    protected Task ForwardSelectedMessageAsync()
    {
        if (!CanForwardSelected())
        {
            Snackbar.Add("You cannot forward this item.", Severity.Warning);
            return Task.CompletedTask;
        }

        IsInlineReplyOpen = true;
        IsInlineForwardOpen = true;
        InlineReplyMode = "Forward";
        InlineReplyBodyHtml = string.Empty;

        return InvokeAsync(StateHasChanged);
    }
    protected async Task SendInlineReplyAsync()
    {
        if (SelectedNotification is null)
            return;

        var plainText = System.Text.RegularExpressions.Regex
            .Replace(InlineReplyBodyHtml ?? string.Empty, "<.*?>", " ")
            .Trim();

        if (string.IsNullOrWhiteSpace(plainText))
        {
            Snackbar.Add("Message body is required.", Severity.Warning);
            return;
        }

        var request = new NotificationMessageCreateRequest
        {
            ConversationId = IsInlineForwardOpen ? null : SelectedNotification.ConversationId,
            ParentMessageId = IsInlineForwardOpen ? null : SelectedNotification.NotificationId,
            CategoryCode = "EMAIL",
            Subject = InlineReplyMode == "Forward"
                ? BuildForwardSubject(SelectedNotification.Subject)
                : BuildReplySubject(SelectedNotification.Subject),
            BodyHtml = InlineReplyBodyHtml,
            BodyPlainText = plainText,
            RecipientResourceIds = IsInlineForwardOpen
                ? new List<string>()
                : new List<string> { SelectedNotification.SenderResourceId ?? string.Empty },
            DeliveryChannelCodes = new List<string> { "EMAIL" },
            SaveAsDraft = false
        };

        request.RecipientResourceIds = request.RecipientResourceIds
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (request.RecipientResourceIds.Count == 0)
        {
            Snackbar.Add("Recipient could not be resolved.", Severity.Warning);
            return;
        }

        var result = await NotificationService.CreateResourceMessageAsync(request);

        if (!result.Succeeded)
        {
            Snackbar.Add(result.Message, Severity.Error);
            return;
        }

        Snackbar.Add("Reply sent successfully.", Severity.Success);

        IsInlineReplyOpen = false;
        InlineReplyBodyHtml = string.Empty;

        //await LoadAsync();
        ConversationThread = (await NotificationService.GetConversationThreadAsync(SelectedNotification.ConversationId!)).ToList();
        IsInlineReplyOpen = false;
        InlineReplyBodyHtml = string.Empty;
        await ReloadInboxOnlyAsync();
        await InvokeAsync(StateHasChanged);
    }
    private static string BuildReplySubject(string? subject)
    {
        var value = subject?.Trim() ?? string.Empty;

        while (value.StartsWith("RE:", StringComparison.OrdinalIgnoreCase))
        {
            value = value[3..].Trim();
        }

        return $"RE: {value}";
    }

    private static string BuildForwardSubject(string? subject)
    {
        var value = subject?.Trim() ?? string.Empty;

        while (value.StartsWith("FW:", StringComparison.OrdinalIgnoreCase) ||
               value.StartsWith("FWD:", StringComparison.OrdinalIgnoreCase))
        {
            var index = value.IndexOf(':');
            value = index >= 0 ? value[(index + 1)..].Trim() : value;
        }

        return $"FW: {value}";
    }
    protected async Task ReturnToAdminGlobalViewAsync()
    {
        if (!IsNotificationAdmin)
            return;

        SelectedResource = null;
        SelectedMailbox = NotificationMailboxFolders.Inbox;

        SelectedNotification = null;
        SelectedInboxItem = null;
        ConversationThread.Clear();
        RootThreadMessage = null;
        IsInlineReplyOpen = false;
        IsInlineForwardOpen = false;
        InlineReplyBodyHtml = string.Empty;

        CenterView = await NotificationService.GetNotificationCenterViewAsync(
            SearchText,
            UnreadOnly);

        Resources = CenterView.Resources;
        InboxItems = CenterView.InboxItems;

        await InvokeAsync(StateHasChanged);
    }
    protected Task CancelInlineReplyAsync()
    {
        IsInlineReplyOpen = false;
        IsInlineForwardOpen = false;
        InlineReplyBodyHtml = string.Empty;

        return InvokeAsync(StateHasChanged);
    }
}