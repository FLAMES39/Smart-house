using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace SmartHouse.Pages.Project_Notification.Pages;

public partial class NotificationAttachmentViewerDialog : ComponentBase
{
    [CascadingParameter] private IMudDialogInstance MudDialog { get; set; } = default!;

    [Parameter] public string FileName { get; set; } = "Attachment.pdf";

    [Parameter] public string ContentType { get; set; } = "application/pdf";

    [Parameter] public byte[] Content { get; set; } = [];

    protected string DocumentPath =>
        $"data:{ContentType};base64,{Convert.ToBase64String(Content)}";

    protected void Close()
    {
        MudDialog.Close();
    }
}