using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using MudBlazor;
using SmartHouse.Modules.Security.Authentication.Notifications.Dtos;
using SmartHouse.Modules.Security.Authentication.Notifications.Interface;
using SmartHouse.Pages.Project_Notification.Dtos;
using Syncfusion.Blazor.RichTextEditor;
using System.Text.RegularExpressions;

using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using MudBlazor;
using SmartHouse.Modules.Security.Authentication.Notifications.Interface;
using SmartHouse.Pages.Project_Notification.Dtos;
using Syncfusion.Blazor.RichTextEditor;

namespace SmartHouse.Pages.Project_Notification.Pages;

public partial class CreateResourceMessageDialog : ComponentBase
{
    [CascadingParameter] private IMudDialogInstance MudDialog { get; set; } = default!;

    [Inject] private IProjectNotificationService NotificationService { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;
    [Inject] private ILogger<CreateResourceMessageDialog> Logger { get; set; } = default!;

    [Parameter] public string? ConversationId { get; set; }
    [Parameter] public string? ParentMessageId { get; set; }
    [Parameter] public string? ReplyToResourceId { get; set; }
    [Parameter] public string? InitialSubject { get; set; }
    [Parameter] public string? InitialBodyHtml { get; set; }
    [Parameter] public string Mode { get; set; } = "Compose";

    protected string FromDisplayName { get; set; } = "Current resource";
    protected string Subject { get; set; } = string.Empty;
    protected string BodyHtml { get; set; } = string.Empty;

    protected bool ShowCc { get; set; }
    protected bool ShowBcc { get; set; }
    protected bool IsBusy { get; set; }

    protected List<ProjectNotificationLookupDto> Resources { get; set; } = new();
    protected List<string> ToResourceIds { get; set; } = new();
    protected List<string> CcResourceIds { get; set; } = new();
    protected List<string> BccResourceIds { get; set; } = new();

    protected string? AttachmentName { get; set; }
    protected string? AttachmentContentType { get; set; }
    protected byte[]? AttachmentContent { get; set; }

    protected List<ToolbarItemModel> ToolbarItems { get; set; } = new()
    {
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
    };

    protected override async Task OnInitializedAsync()
    {
        Resources = (await NotificationService.GetResourcesAsync()).ToList();

        Subject = BuildSubject(InitialSubject, Mode);

        if (!string.IsNullOrWhiteSpace(InitialBodyHtml))
        {
            BodyHtml = Mode.Equals("Reply", StringComparison.OrdinalIgnoreCase)
                ? $"<p></p><br/><hr/><div style='color:#64748b;font-size:13px;'>Previous message:</div>{InitialBodyHtml}"
                : InitialBodyHtml;
        }

        if (!string.IsNullOrWhiteSpace(ReplyToResourceId))
            ToResourceIds = new List<string> { ReplyToResourceId };
    }

    protected void ToggleCc()
    {
        ShowCc = !ShowCc;
    }

    protected void ToggleBcc()
    {
        ShowBcc = !ShowBcc;
    }

    protected async Task SendAsync()
    {
        await SubmitAsync(saveAsDraft: false);
    }

    protected async Task SaveDraftAsync()
    {
        await SubmitAsync(saveAsDraft: true);
    }

    private async Task SubmitAsync(bool saveAsDraft)
    {
        if (IsBusy)
            return;

        try
        {
            IsBusy = true;

            var recipients = ToResourceIds
                .Concat(CcResourceIds)
                .Concat(BccResourceIds)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (!saveAsDraft && recipients.Count == 0)
            {
                Snackbar.Add("Select at least one recipient.", Severity.Warning);
                return;
            }

            if (string.IsNullOrWhiteSpace(Subject))
            {
                Snackbar.Add("Subject is required.", Severity.Warning);
                return;
            }

            var plainText = StripHtml(BodyHtml);

            if (!saveAsDraft && string.IsNullOrWhiteSpace(plainText))
            {
                Snackbar.Add("Message body is required.", Severity.Warning);
                return;
            }

            var request = new NotificationMessageCreateRequest
            {
                ConversationId = ConversationId,
                ParentMessageId = ParentMessageId,
                CategoryCode = "Email",
                Subject = Subject.Trim(),
                BodyHtml = BodyHtml ?? string.Empty,
                BodyPlainText = plainText,
                RecipientResourceIds = recipients,
                DeliveryChannelCodes = new List<string> { "SYSTEM" },
                AttachmentName = AttachmentName,
                AttachmentContentType = AttachmentContentType,
                AttachmentContent = AttachmentContent,
                SaveAsDraft = saveAsDraft
            };

            var result = await NotificationService.CreateResourceMessageAsync(request);

            if (!result.Succeeded)
            {
                Snackbar.Add(result.Message, Severity.Error);
                return;
            }

            Snackbar.Add(saveAsDraft ? "Draft saved successfully." : "Message sent successfully.", Severity.Success);
            MudDialog.Close(DialogResult.Ok(result));
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Failed to submit resource message.");
            Snackbar.Add("Failed to submit message.", Severity.Error);
        }
        finally
        {
            IsBusy = false;
        }
    }

    protected async Task OnFileSelectedAsync(InputFileChangeEventArgs args)
    {
        var file = args.File;

        if (file is null)
            return;

        const long maxAllowedSize = 10 * 1024 * 1024;

        if (file.Size > maxAllowedSize)
        {
            Snackbar.Add("Maximum attachment size is 10 MB.", Severity.Warning);
            return;
        }

        await using var stream = file.OpenReadStream(maxAllowedSize);
        using var memory = new MemoryStream();

        await stream.CopyToAsync(memory);

        AttachmentName = file.Name;
        AttachmentContentType = file.ContentType;
        AttachmentContent = memory.ToArray();
    }

    protected void RemoveAttachment()
    {
        AttachmentName = null;
        AttachmentContentType = null;
        AttachmentContent = null;
    }

    protected void Cancel()
    {
        MudDialog.Cancel();
    }

    private static string BuildSubject(string? original, string mode)
    {
        var subject = original?.Trim() ?? string.Empty;

        if (string.IsNullOrWhiteSpace(subject))
            return string.Empty;

        if (mode.Equals("Reply", StringComparison.OrdinalIgnoreCase) &&
            !subject.StartsWith("RE:", StringComparison.OrdinalIgnoreCase))
            return $"RE: {subject}";

        if (mode.Equals("Forward", StringComparison.OrdinalIgnoreCase) &&
            !subject.StartsWith("FW:", StringComparison.OrdinalIgnoreCase))
            return $"FW: {subject}";

        return subject;
    }

    private static string StripHtml(string? html)
    {
        if (string.IsNullOrWhiteSpace(html))
            return string.Empty;

        var withoutTags = Regex.Replace(html, "<.*?>", " ");
        return Regex.Replace(withoutTags, "\\s+", " ").Trim();
    }
}