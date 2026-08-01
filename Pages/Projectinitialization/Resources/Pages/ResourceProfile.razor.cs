using Microsoft.AspNetCore.Components;
using MudBlazor;
using SmartHouse.Pages.Projectinitialization.Resources.Dtos;
using SmartHouse.Pages.Projectinitialization.Resources.Interfaces;
using Syncfusion.Blazor.Grids;
using Syncfusion.Blazor.Notifications;

namespace SmartHouse.Pages.Projectinitialization.Resources.Pages;

public class ResourceProfileBase : ComponentBase
{
    [Inject] protected IResourceOnboardingService ResourceOnboardingService { get; set; } = default!;

    [Inject] protected NavigationManager NavigationManager { get; set; } = default!;

    [Parameter] public int? ActiveTab { get; set; }

    protected SfToast? _toast;

    protected ResourceProfileView? _profileView;

    protected readonly GridPageSettings _gridPageSettings = new()
    {
        PageSize = 5
    };

    protected bool _isLoading = true;

    protected bool _showOnboardingEditor;

    protected bool _showDocumentDialog;

    protected string _documentDialogTitle = "Document Preview";

    protected string? _documentSource;

    protected int _activeTabIndex;

    protected bool HasProfileImage =>
        _profileView?.Profile.Picture is { Length: > 0 };


    protected string ResourceIdText =>_profileView?.Profile.ResourceId?.ToString() ?? "-";
    public string _typedGreeting = string.Empty;
    public string _typedName = string.Empty;
    public bool _typingStarted;
    public CancellationTokenSource? _typingCts;
    protected override async Task OnInitializedAsync()
    {
        _activeTabIndex = ActiveTab.GetValueOrDefault(0);

        if (_activeTabIndex < 0 || _activeTabIndex > 5)
            _activeTabIndex = 0;

        await LoadProfileAsync();
    }
    protected Task HandleOnboardingClosedAsync()
    {
        _showOnboardingEditor = false;
        return Task.CompletedTask;
    }
    protected string? ProfileImageSource
    {
        get
        {
            if (_profileView?.Profile.Picture is null || _profileView.Profile.Picture.Length == 0)
                return null;

            var contentType = string.IsNullOrWhiteSpace(_profileView.Profile.PictureContentType)
                ? "image/png"
                : _profileView.Profile.PictureContentType;

            return $"data:{contentType};base64,{Convert.ToBase64String(_profileView.Profile.Picture)}";
        }
    }

    private string GreetingText => GetGreetingText();

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (_typingStarted || _profileView is null || _isLoading)
            return;

        _typingStarted = true;
        _typingCts = new CancellationTokenSource();

        await RunProfileGreetingTypingAsync(_typingCts.Token);
    }

    private async Task RunProfileGreetingTypingAsync(CancellationToken cancellationToken)
    {
        var greeting = $"{GreetingText}! ";
        var name = _profileView?.DisplayName?.Trim();

        if (string.IsNullOrWhiteSpace(name))
            name = "User";

        _typedGreeting = string.Empty;
        _typedName = string.Empty;

        foreach (var letter in greeting)
        {
            cancellationToken.ThrowIfCancellationRequested();

            _typedGreeting += letter;
            await InvokeAsync(StateHasChanged);
            await Task.Delay(55, cancellationToken);
        }

        foreach (var letter in name)
        {
            cancellationToken.ThrowIfCancellationRequested();

            _typedName += letter;
            await InvokeAsync(StateHasChanged);
            await Task.Delay(65, cancellationToken);
        }

        await Task.Delay(900, cancellationToken);

        while (!cancellationToken.IsCancellationRequested)
        {
            _typedName = string.Empty;
            await InvokeAsync(StateHasChanged);
            await Task.Delay(350, cancellationToken);

            foreach (var letter in name)
            {
                cancellationToken.ThrowIfCancellationRequested();

                _typedName += letter;
                await InvokeAsync(StateHasChanged);
                await Task.Delay(80, cancellationToken);
            }

            await Task.Delay(1600, cancellationToken);
        }
    }

    protected virtual void Dispose(bool disposing)
    {
        if (disposing)
        {
            _typingCts?.Cancel();
            _typingCts?.Dispose();
        }
    }

    private static string GetGreetingText()
    {
        var hour = DateTime.Now.Hour;

        if (hour < 12)
            return "Good morning";

        if (hour < 17)
            return "Good afternoon";

        return "Good evening";
    }


    protected async Task LoadProfileAsync()
    {
        try
        {
            _isLoading = true;

            _profileView = await ResourceOnboardingService.GetCurrentResourceProfileAsync();

            if (_profileView is null)
            {
                await ShowToastAsync(
                    "Profile",
                    "The resource profile could not be loaded.",
                    "e-toast-warning");
            }
        }
        catch (Exception ex)
        {
            await ShowToastAsync(
                "Profile Load Failed",
                ex.Message,
                "e-toast-danger");
        }
        finally
        {
            _isLoading = false;
        }
    }
    protected static string GetDocumentExtension(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
            return "FILE";

        var extension = Path.GetExtension(fileName)
            .Replace(".", string.Empty)
            .Trim()
            .ToUpperInvariant();

        return string.IsNullOrWhiteSpace(extension)
            ? "FILE"
            : extension.Length > 4
                ? extension[..4]
                : extension;
    }
    protected Task OpenOnboardingEditorAsync()
    {
        _showOnboardingEditor = true;
        return Task.CompletedTask;
    }

    protected async Task HandleOnboardingCompletedAsync()
    {
        _showOnboardingEditor = false;

        await LoadProfileAsync();

        await ShowToastAsync(
            "Profile Updated",
            "Your profile changes have been submitted successfully.",
            "e-toast-success");

        await InvokeAsync(StateHasChanged);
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
            : fileName;

        _documentSource = $"data:{resolvedContentType};base64,{Convert.ToBase64String(content)}";
        _showDocumentDialog = true;
    }

    protected static string DisplayValue(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? "-"
            : value.Trim();
    }
    protected string? FinalApproverImageSource
    {
        get
        {
            if (_profileView?.FinalApproverPicture is null ||
                _profileView.FinalApproverPicture.Length == 0)
                return null;

            var contentType = string.IsNullOrWhiteSpace(_profileView.FinalApproverPictureContentType)
                ? "image/png"
                : _profileView.FinalApproverPictureContentType;

            return $"data:{contentType};base64,{Convert.ToBase64String(_profileView.FinalApproverPicture)}";
        }
    }
    protected async Task ShowToastAsync(string title, string content, string cssClass)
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

    private static string ResolveContentType(string? fileName, string? contentType)
    {
        if (!string.IsNullOrWhiteSpace(contentType))
            return contentType;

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

public sealed class ProfileInfoRow : ComponentBase
{
    [Parameter] public string Icon { get; set; } = string.Empty;

    [Parameter] public Color Color { get; set; } = Color.Default;

    [Parameter] public string Label { get; set; } = string.Empty;

    [Parameter] public string Value { get; set; } = string.Empty;

    protected override void BuildRenderTree(Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder builder)
    {
        var sequence = 0;

        builder.OpenElement(sequence++, "div");
        builder.AddAttribute(sequence++, "class", "resource-info-row");

        builder.OpenComponent<MudIcon>(sequence++);
        builder.AddAttribute(sequence++, "Icon", Icon);
        builder.AddAttribute(sequence++, "Color", Color);
        builder.AddAttribute(sequence++, "Size", Size.Small);
        builder.AddComponentReferenceCapture(sequence++, _ => { });
        builder.CloseComponent();

        builder.OpenElement(sequence++, "div");
        builder.AddAttribute(sequence++, "class", "resource-info-text");
        builder.OpenElement(sequence++, "span");
        builder.AddAttribute(sequence++, "class", "resource-info-label");
        builder.AddContent(sequence++, $"{Label}:");
        builder.CloseElement();

        builder.OpenElement(sequence++, "span");
        builder.AddAttribute(sequence++, "class", "resource-info-value");
        builder.AddContent(sequence++, Value);
        builder.CloseElement();
        builder.CloseElement();
        builder.CloseElement();
    }
}

public sealed class ProfileSectionHeader : ComponentBase
{
    [Parameter] public string IconCss { get; set; } = string.Empty;

    [Parameter] public string Title { get; set; } = string.Empty;

    protected override void BuildRenderTree(Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder builder)
    {
        var sequence = 0;

        builder.OpenElement(sequence++, "div");
        builder.AddAttribute(sequence++, "class", "resource-section-header");

        builder.OpenElement(sequence++, "div");
        builder.AddAttribute(sequence++, "class", "resource-section-header-icon");

        builder.OpenElement(sequence++, "i");
        builder.AddAttribute(sequence++, "class", IconCss);
        builder.CloseElement();

        builder.CloseElement();

        builder.OpenElement(sequence++, "div");
        builder.AddAttribute(sequence++, "class", "resource-section-header-title");

        builder.OpenElement(sequence++, "span");
        builder.AddContent(sequence++, Title);
        builder.CloseElement();

        builder.CloseElement();
        builder.CloseElement();
    }
}

public sealed class ProfileDisplayField : ComponentBase
{
    [Parameter] public string Label { get; set; } = string.Empty;

    [Parameter] public string Value { get; set; } = string.Empty;

    protected override void BuildRenderTree(Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder builder)
    {
        var sequence = 0;

        builder.OpenElement(sequence++, "div");
        builder.AddAttribute(sequence++, "class", "resource-display-field");

        builder.OpenElement(sequence++, "label");
        builder.AddContent(sequence++, Label);
        builder.CloseElement();

        builder.OpenComponent<MudTextField<string>>(sequence++);
        builder.AddAttribute(sequence++, "Value", Value);
        builder.AddAttribute(sequence++, "ReadOnly", true);
        builder.AddAttribute(sequence++, "Variant", Variant.Filled);
        builder.AddAttribute(sequence++, "FullWidth", true);
        builder.CloseComponent();

        builder.CloseElement();
    }
}