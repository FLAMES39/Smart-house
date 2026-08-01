using Microsoft.AspNetCore.Components;
using MudBlazor;
using SmartHouse.Modules.Security.Authentication.Notifications.Dtos;
using SmartHouse.Modules.Security.Authentication.Notifications.Interface;
using SmartHouse.Modules.Security.Identity.Claims;
using SmartHouse.Pages.Project_Notification.Dtos;
using Syncfusion.Blazor.Inputs;
using Syncfusion.Blazor.RichTextEditor;
using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Text.RegularExpressions;

namespace SmartHouse.Pages.Project_Notification.Pages;

public partial class CreateProjectNotificationDialog : ComponentBase
{
    [CascadingParameter] private IMudDialogInstance MudDialog { get; set; } = default!;
    protected List<NotificationTokenDto> Tokens { get; set; } = new();
    [Parameter] public string? SelectedResourceId { get; set; }

    [Inject] private IProjectNotificationService NotificationService { get; set; } = default!;
    [Inject] private ICurrentUserService CurrentUserService { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;
    [Inject] private ILogger<CreateProjectNotificationDialog> Logger { get; set; } = default!;

    protected CreateProjectNotificationDialogModel Model { get; set; } = new();

    protected List<NotificationCategoryDto> Categories { get; set; } = new();
    protected List<NotificationTargetScopeDto> TargetScopes { get; set; } = new();
    protected List<NotificationDeliveryChannelDto> DeliveryChannels { get; set; } = new();

    protected List<ProjectNotificationLookupDto> Projects { get; set; } = new();
    protected List<ProjectNotificationLookupDto> Tasks { get; set; } = new();
    protected List<ProjectNotificationLookupDto> Resources { get; set; } = new();

    protected bool IsLoading { get; set; } = true;
    protected bool IsSaving { get; set; }
    protected char MentionCharacter { get; set; } = '@';
    protected bool RequiresProject { get; set; }
    protected bool RequiresTask { get; set; }
    protected bool RequiresResource { get; set; }
    protected bool TargetAllResources { get; set; }
    protected string BodyEditorPlaceholder { get; } =
        "Write notification message here. Type @ to insert a token...";
    protected List<ProjectNotificationMentionTokenItem> MentionTokens { get; set; } = new();
    protected sealed class ProjectNotificationMentionTokenItem
    {
        public string Text { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
    }

    protected List<ToolbarItemModel> ToolbarItems { get; } =
    [
        new() { Command = ToolbarCommand.Bold },
        new() { Command = ToolbarCommand.Italic },
        new() { Command = ToolbarCommand.Underline },
        new() { Command = ToolbarCommand.FontSize },
        new() { Command = ToolbarCommand.FontColor },
        new() { Command = ToolbarCommand.BackgroundColor },
        new() { Command = ToolbarCommand.OrderedList },
        new() { Command = ToolbarCommand.UnorderedList },
        new() { Command = ToolbarCommand.CreateLink },
        new() { Command = ToolbarCommand.Undo },
        new() { Command = ToolbarCommand.Redo }
    ];

    protected override async Task OnInitializedAsync()
    {
        try
        {
            IsLoading = true;

            Categories = (await NotificationService.GetActiveCategoriesAsync()).ToList();
            TargetScopes = (await NotificationService.GetActiveTargetScopesAsync()).ToList();
            DeliveryChannels = (await NotificationService.GetActiveDeliveryChannelsAsync()).ToList();
            Tokens = (await NotificationService.GetActiveTokensAsync()).ToList();
            MentionTokens = Tokens
                .Where(x => !string.IsNullOrWhiteSpace(x.TokenCode))
                .Select(x => new ProjectNotificationMentionTokenItem
                {
                    Text = x.TokenCode.Trim(),
                    Description = string.IsNullOrWhiteSpace(x.TokenName)
                        ? x.TokenCode.Trim()
                        : x.TokenName.Trim()
                })
                .ToList();
            Projects = (await NotificationService.GetProjectsAsync()).ToList();
            Resources = (await NotificationService.GetResourcesAsync()).ToList();

            var systemChannel = DeliveryChannels.FirstOrDefault(x =>
                string.Equals(x.ChannelCode, "SYSTEM", StringComparison.OrdinalIgnoreCase));

            if (systemChannel is not null)
                Model.DeliveryChannelCodes.Add(systemChannel.ChannelCode);

            if (!string.IsNullOrWhiteSpace(SelectedResourceId))
            {
                Model.ResourceId = SelectedResourceId;

                var resourceScope = TargetScopes.FirstOrDefault(x => IsEnabled(x.RequiresResource));

                if (resourceScope is not null)
                    await ApplyTargetScopeAsync(resourceScope.ScopeCode);
            }
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Failed to initialise create notification dialog.");
            Snackbar.Add("Failed to prepare notification form.", Severity.Error);
        }
        finally
        {
            IsLoading = false;
        }
    }

    protected async Task OnTargetScopeChangedAsync(string value)
    {
        await ApplyTargetScopeAsync(value);
    }

    private async Task ApplyTargetScopeAsync(string? scopeCode)
    {
        Model.TargetScopeCode = scopeCode ?? string.Empty;

        var scope = TargetScopes.FirstOrDefault(x =>
            string.Equals(x.ScopeCode, Model.TargetScopeCode, StringComparison.OrdinalIgnoreCase));

        RequiresProject = scope is not null && IsEnabled(scope.RequiresProject);
        RequiresTask = scope is not null && IsEnabled(scope.RequiresTask);
        RequiresResource = scope is not null && IsEnabled(scope.RequiresResource);
        TargetAllResources = scope is not null && IsEnabled(scope.TargetAllResources);

        if (!RequiresProject)
            Model.ProjectId = null;

        if (!RequiresTask)
            Model.TaskId = null;

        if (!RequiresResource)
            Model.ResourceId = null;

        Tasks.Clear();

        if (RequiresTask && !string.IsNullOrWhiteSpace(Model.ProjectId))
        {
            Tasks = (await NotificationService.GetTasksByProjectAsync(Model.ProjectId)).ToList();
        }

        await InvokeAsync(StateHasChanged);
    }

    protected async Task OnProjectChangedAsync(string value)
    {
        Model.ProjectId = value;
        Model.TaskId = null;
        Tasks.Clear();

        if (!string.IsNullOrWhiteSpace(Model.ProjectId))
            Tasks = (await NotificationService.GetTasksByProjectAsync(Model.ProjectId)).ToList();

        await InvokeAsync(StateHasChanged);
    }

    protected async Task OnAttachmentSelectedAsync(UploadChangeEventArgs args)
    {
        var selectedFile = args.Files.FirstOrDefault();

        if (selectedFile is null)
            return;

        await using var readStream = selectedFile.File.OpenReadStream(10 * 1024 * 1024);
        using var memoryStream = new MemoryStream();

        await readStream.CopyToAsync(memoryStream);

        Model.AttachmentContent = memoryStream.ToArray();
        Model.AttachmentName = selectedFile.FileInfo.Name;
        Model.AttachmentContentType = selectedFile.FileInfo.MimeContentType;

        await InvokeAsync(StateHasChanged);
    }

    protected void RemoveAttachment()
    {
        Model.AttachmentContent = null;
        Model.AttachmentName = null;
        Model.AttachmentContentType = null;
    }

    protected async Task CreateAsync()
    {
        try
        {
            IsSaving = true;

            ValidateModel();

            var currentUser = await CurrentUserService.GetCurrentUserAsync();

            int? resourceId = null;

            if (!string.IsNullOrWhiteSpace(Model.ResourceId) &&
                int.TryParse(Model.ResourceId, out var parsedResourceId))
            {
                resourceId = parsedResourceId;
            }

            Model.BodyPlainText = HtmlToPlainText(Model.BodyHtml);

            var request = new ProjectNotificationCreateRequest
            {
                CategoryCode = Model.CategoryCode,
                TargetScopeCode = Model.TargetScopeCode,
                ProjectId = Model.ProjectId,
                TaskId = Model.TaskId,
                ResourceId = resourceId,
                Subject = Model.Subject.Trim(),
                BodyHtml = Model.BodyHtml,
                BodyPlainText = Model.BodyPlainText,
                ExpiryDate = Model.ExpiryDate,
                DeliveryChannelCodes = Model.DeliveryChannelCodes,
                AttachmentName = Model.AttachmentName,
                AttachmentContentType = Model.AttachmentContentType,
                AttachmentContent = Model.AttachmentContent,
                CreatedBy = currentUser.UserId
            };

            var result = await NotificationService.CreateNotificationAsync(request);

            if (!result.Succeeded)
            {
                Snackbar.Add(result.Message, Severity.Error);
                return;
            }

            MudDialog.Close(DialogResult.Ok(result.NotificationId));
        }
        catch (ValidationException ex)
        {
            Snackbar.Add(ex.Message, Severity.Warning);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Failed to create notification.");
            Snackbar.Add("Failed to create notification.", Severity.Error);
        }
        finally
        {
            IsSaving = false;
        }
    }

    private void ValidateModel()
    {
        if (string.IsNullOrWhiteSpace(Model.CategoryCode))
            throw new ValidationException("Notice category is required.");

        if (string.IsNullOrWhiteSpace(Model.TargetScopeCode))
            throw new ValidationException("Audience scope is required.");

        if (RequiresProject && string.IsNullOrWhiteSpace(Model.ProjectId))
            throw new ValidationException("Project is required for the selected audience scope.");

        if (RequiresTask && string.IsNullOrWhiteSpace(Model.TaskId))
            throw new ValidationException("Task is required for the selected audience scope.");

        if (RequiresResource && string.IsNullOrWhiteSpace(Model.ResourceId))
            throw new ValidationException("Resource is required for the selected audience scope.");

        if (string.IsNullOrWhiteSpace(Model.Subject))
            throw new ValidationException("Subject is required.");

        if (string.IsNullOrWhiteSpace(HtmlToPlainText(Model.BodyHtml)))
            throw new ValidationException("Message body is required.");

        if (Model.DeliveryChannelCodes.Count == 0)
            throw new ValidationException("Select at least one delivery channel.");
    }

    protected void Cancel()
    {
        MudDialog.Cancel();
    }

    private static bool IsEnabled(string? value)
    {
        return string.Equals(value, "1", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, "true", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, "yes", StringComparison.OrdinalIgnoreCase);
    }

    private static string HtmlToPlainText(string? html)
    {
        if (string.IsNullOrWhiteSpace(html))
            return string.Empty;

        var withoutTags = Regex.Replace(html, "<.*?>", " ");
        return WebUtility.HtmlDecode(withoutTags).Trim();
    }
}