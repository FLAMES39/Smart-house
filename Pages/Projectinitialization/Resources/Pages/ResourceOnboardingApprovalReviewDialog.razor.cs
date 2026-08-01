using Microsoft.AspNetCore.Components;
using MudBlazor;
using SmartHouse.Pages.Projectinitialization.Resources.Dtos;
using SmartHouse.Pages.Projectinitialization.Resources.Interfaces;
using Syncfusion.Blazor.Notifications;

namespace SmartHouse.Pages.Projectinitialization.Resources.Pages;

public class ResourceOnboardingApprovalReviewDialogBase : ComponentBase
{
    [Inject] protected IResourceOnboardingApprovalService ApprovalService { get; set; } = default!;
    [Inject] protected IDialogService DialogService { get; set; } = default!;
    [Inject] protected ILogger<ResourceOnboardingApprovalReviewDialogBase> Logger { get; set; } = default!;
    [Parameter] public bool CanAction { get; set; }
    [CascadingParameter] protected IMudDialogInstance MudDialog { get; set; } = default!;

    [Parameter] public string RequestNo { get; set; } = string.Empty;
    [Parameter] public int ResourceId { get; set; }

    protected SfToast? _toast;

    protected ResourceProfileView? _review;

    protected bool _isLoading = true;
    protected bool _isProcessing;

    protected bool _showDocumentDialog;
    protected string _documentDialogTitle = "Document Preview";
    protected string? _documentSource;

    private readonly List<string> _openSections = new()
    {
        "Personal",
        "Basic",
        "Emergency"
    };

    protected override async Task OnInitializedAsync()
    {
        await LoadReviewAsync();
    }

    protected async Task LoadReviewAsync()
    {
        try
        {
            _isLoading = true;

            if (string.IsNullOrWhiteSpace(RequestNo))
                throw new InvalidOperationException("Request number is missing.");

            if (ResourceId <= 0)
                throw new InvalidOperationException("Resource ID is invalid.");

            _review = await ApprovalService.GetReviewAsync(RequestNo, ResourceId);
        }
        catch (Exception ex)
        {
            Logger.LogError(
                ex,
                "Failed to load resource onboarding approval review. RequestNo: {RequestNo}, ResourceId: {ResourceId}",
                RequestNo,
                ResourceId);

            await ShowToastAsync(
                "Load Failed",
                ex.Message,
                "e-toast-danger");
        }
        finally
        {
            _isLoading = false;
        }
    }

    protected bool IsOpen(string key)
    {
        return _openSections.Contains(key, StringComparer.OrdinalIgnoreCase);
    }

    protected Task ToggleReviewSectionAsync(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
            return Task.CompletedTask;

        if (IsOpen(key))
        {
            _openSections.RemoveAll(x => string.Equals(x, key, StringComparison.OrdinalIgnoreCase));
            return Task.CompletedTask;
        }

        ApplyAccordionRules(key);

        _openSections.Add(key);

        return Task.CompletedTask;
    }

    private void ApplyAccordionRules(string key)
    {
        var isParent = key is "Personal" or "Education" or "Benevolence" or "Statutory";
        var isPersonalChild = key is "Basic" or "Emergency" or "Kin";

        if (isParent)
        {
            if (key == "Personal")
            {
                _openSections.RemoveAll(x =>
                    x is "Education" or "Benevolence" or "Statutory");
            }
            else
            {
                _openSections.RemoveAll(x => x == "Personal");

                var openedParents = _openSections
                    .Where(x => x is "Education" or "Benevolence" or "Statutory")
                    .ToList();

                if (openedParents.Count >= 2)
                    _openSections.Remove(openedParents.First());
            }
        }

        if (isPersonalChild)
        {
            var openedChildren = _openSections
                .Where(x => x is "Basic" or "Emergency" or "Kin")
                .ToList();

            if (openedChildren.Count >= 2)
                _openSections.Remove(openedChildren.First());
        }
    }

    protected async Task ApproveAsync()
    {
        if (_isProcessing)
            return;

        try
        {
            _isProcessing = true;

            await ApprovalService.ApproveAsync(new ResourceOnboardingApprovalDecision
            {
                RequestNo = RequestNo,
                ResourceId = ResourceId,
                Comment = "Approved via resource onboarding approval review."
            });

            await ShowToastAsync(
                "Approved",
                "The resource onboarding request has been approved successfully.",
                "e-toast-success");

            await Task.Delay(800);

            MudDialog.Close(DialogResult.Ok(true));
        }
        catch (Exception ex)
        {
            Logger.LogError(
                ex,
                "Failed to approve resource onboarding request. RequestNo: {RequestNo}, ResourceId: {ResourceId}",
                RequestNo,
                ResourceId);

            await ShowToastAsync(
                "Approval Failed",
                ex.Message,
                "e-toast-danger");
        }
        finally
        {
            _isProcessing = false;
        }
    }

    protected async Task RejectAsync()
    {
        if (_isProcessing)
            return;

        try
        {
            var dialog = await DialogService.ShowAsync<ResourceOnboardingRejectionDialog>(
                string.Empty,
                new DialogParameters(),
                new DialogOptions
                {
                    MaxWidth = MaxWidth.Small,
                    FullWidth = true,
                    CloseButton = false,
                    BackdropClick = false,
                    CloseOnEscapeKey = false
                });

            var result = await dialog.Result;

            if (result.Canceled)
                return;

            var reason = result.Data?.ToString();

            if (string.IsNullOrWhiteSpace(reason))
            {
                await ShowToastAsync(
                    "Validation",
                    "A rejection reason is required.",
                    "e-toast-warning");

                return;
            }

            _isProcessing = true;

            await ApprovalService.RejectAsync(new ResourceOnboardingApprovalDecision
            {
                RequestNo = RequestNo,
                ResourceId = ResourceId,
                Comment = reason
            });

            await ShowToastAsync(
                "Rejected",
                "The resource onboarding request has been rejected successfully.",
                "e-toast-success");

            await Task.Delay(800);

            MudDialog.Close(DialogResult.Ok(true));
        }
        catch (Exception ex)
        {
            Logger.LogError(
                ex,
                "Failed to reject resource onboarding request. RequestNo: {RequestNo}, ResourceId: {ResourceId}",
                RequestNo,
                ResourceId);

            await ShowToastAsync(
                "Rejection Failed",
                ex.Message,
                "e-toast-danger");
        }
        finally
        {
            _isProcessing = false;
        }
    }

    protected void Cancel()
    {
        MudDialog.Cancel();
    }

    protected async Task OpenDocumentAsync(
        string? fileName,
        string? contentType,
        byte[]? content)
    {
        if (content is null || content.Length == 0)
        {
            await ShowToastAsync(
                "Document",
                "No document content is available.",
                "e-toast-warning");

            return;
        }

        var resolvedContentType = ResolveContentType(fileName, contentType);

        _documentDialogTitle = string.IsNullOrWhiteSpace(fileName)
            ? "Document Preview"
            : fileName.Trim();

        _documentSource = $"data:{resolvedContentType};base64,{Convert.ToBase64String(content)}";
        _showDocumentDialog = true;
    }

    protected static string DisplayValue(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? "-"
            : value.Trim();
    }

    protected async Task ShowToastAsync(
        string title,
        string content,
        string cssClass)
    {
        if (_toast is null)
            return;

        await _toast.ShowAsync(new ToastModel
        {
            Title = title,
            Content = content,
            CssClass = cssClass
        });
    }

    private static string ResolveContentType(
        string? fileName,
        string? contentType)
    {
        if (!string.IsNullOrWhiteSpace(contentType))
            return contentType.Trim();

        if (string.IsNullOrWhiteSpace(fileName))
            return "application/octet-stream";

        var extension = Path.GetExtension(fileName).ToLowerInvariant();

        return extension switch
        {
            ".pdf" => "application/pdf",
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".gif" => "image/gif",
            ".txt" => "text/plain",
            ".doc" => "application/msword",
            ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            ".xls" => "application/vnd.ms-excel",
            ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            _ => "application/octet-stream"
        };
    }
}

public sealed class ReviewAccordionCard : ComponentBase
{
    [Parameter] public string KeyName { get; set; } = string.Empty;
    [Parameter] public string Title { get; set; } = string.Empty;
    [Parameter] public string IconCss { get; set; } = string.Empty;
    [Parameter] public bool Expanded { get; set; }
    [Parameter] public bool CompactBody { get; set; }
    [Parameter] public RenderFragment? ChildContent { get; set; }
    [Parameter] public EventCallback<string> OnToggle { get; set; }

    protected override void BuildRenderTree(Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder builder)
    {
        var seq = 0;

        builder.OpenElement(seq++, "div");
        builder.AddAttribute(seq++, "class", "review-accordion-card");

        builder.OpenElement(seq++, "div");
        builder.AddAttribute(seq++, "class", "review-accordion-header");
        builder.AddAttribute(seq++, "onclick", EventCallback.Factory.Create(this, () => OnToggle.InvokeAsync(KeyName)));

        builder.OpenElement(seq++, "div");
        builder.AddAttribute(seq++, "class", "review-accordion-icon");

        builder.OpenElement(seq++, "i");
        builder.AddAttribute(seq++, "class", IconCss);
        builder.CloseElement();

        builder.CloseElement();

        builder.OpenElement(seq++, "div");
        builder.AddAttribute(seq++, "class", "review-accordion-title");

        builder.OpenElement(seq++, "span");
        builder.AddContent(seq++, Title);
        builder.CloseElement();

        builder.OpenElement(seq++, "i");
        builder.AddAttribute(seq++, "class", Expanded ? "fa-solid fa-chevron-up" : "fa-solid fa-chevron-down");
        builder.CloseElement();

        builder.CloseElement();
        builder.CloseElement();

        if (Expanded)
        {
            builder.OpenElement(seq++, "div");
            builder.AddAttribute(seq++, "class", CompactBody ? "review-accordion-body compact" : "review-accordion-body");
            builder.AddContent(seq++, ChildContent);
            builder.CloseElement();
        }

        builder.CloseElement();
    }
}

public sealed class ReviewField : ComponentBase
{
    [Parameter] public string Label { get; set; } = string.Empty;
    [Parameter] public string Value { get; set; } = string.Empty;

    protected override void BuildRenderTree(Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder builder)
    {
        var seq = 0;

        builder.OpenElement(seq++, "div");
        builder.AddAttribute(seq++, "class", "resource-review-field");

        builder.OpenElement(seq++, "span");
        builder.AddAttribute(seq++, "class", "resource-review-field-label");
        builder.AddContent(seq++, Label);
        builder.CloseElement();

        builder.OpenElement(seq++, "span");
        builder.AddAttribute(seq++, "class", "resource-review-field-value");
        builder.AddAttribute(seq++, "title", Value);
        builder.AddContent(seq++, string.IsNullOrWhiteSpace(Value) ? "-" : Value);
        builder.CloseElement();

        builder.CloseElement();
    }
}