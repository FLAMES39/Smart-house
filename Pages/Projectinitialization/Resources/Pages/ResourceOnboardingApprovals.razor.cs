using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.WebUtilities;
using MudBlazor;
using SmartHouse.Pages.Projectinitialization.Resources.Dtos;
using SmartHouse.Pages.Projectinitialization.Resources.Interfaces;
using Syncfusion.Blazor.Calendars;
using Syncfusion.Blazor.Inputs;
using Syncfusion.Blazor.Notifications;

namespace SmartHouse.Pages.Projectinitialization.Resources.Pages;

public class ResourceOnboardingApprovalsBase : ComponentBase
{
    [Inject] protected IResourceOnboardingApprovalService ApprovalService { get; set; } = default!;
    [Inject] protected IDialogService DialogService { get; set; } = default!;
    [Inject] protected ILogger<ResourceOnboardingApprovalsBase> Logger { get; set; } = default!;

    protected SfToast? _toast;

    protected int _selectedTab;
    protected bool _isLoading = true;
    [Inject] protected NavigationManager NavigationManager { get; set; } = default!;
    protected List<ResourceOnboardingApprovalListItem> _onboardingItems = new();
    protected List<ResourceOnboardingApprovalListItem> _pendingItems = new();

    protected List<ResourceOnboardingApprovalListItem> _filteredOnboardingItems = new();
    protected List<ResourceOnboardingApprovalListItem> _filteredPendingItems = new();

    protected string? _searchText;
    protected DateTime? _startDate;
    protected DateTime? _endDate;

    protected override async Task OnInitializedAsync()
    {
        var uri = NavigationManager.ToAbsoluteUri(NavigationManager.Uri);
        var query = QueryHelpers.ParseQuery(uri.Query);

        if (query.TryGetValue("tab", out var tabValue) &&
            string.Equals(tabValue, "pending", StringComparison.OrdinalIgnoreCase))
        {
            _selectedTab = 1;
        }
        await LoadApprovalPageAsync();
    }
    protected async Task LoadApprovalPageAsync()
    {
        try
        {
            _isLoading = true;

            var onboardingsTask = ApprovalService.GetOnboardingsForCurrentApproverAsync();
            var pendingTask = ApprovalService.GetPendingForCurrentApproverAsync();

            await Task.WhenAll(onboardingsTask, pendingTask);

            _onboardingItems = onboardingsTask.Result.ToList();
            _pendingItems = pendingTask.Result.ToList();

            await ApplyFiltersAsync();
        }
        catch (UnauthorizedAccessException ex)
        {
            Logger.LogWarning(ex, "Current user is not authorized to load onboarding approval page.");
            ClearAllLists();
            await ShowToastAsync("Access Denied", ex.Message, "e-toast-warning");
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Failed to load onboarding approval page.");
            ClearAllLists();
            await ShowToastAsync("Load Failed", ex.Message, "e-toast-danger");
        }
        finally
        {
            _isLoading = false;
        }
    }

    protected async Task LoadOnboardingsAsync()
    {
        try
        {
            var rows = await ApprovalService.GetOnboardingsForCurrentApproverAsync();

            _onboardingItems = rows.ToList();
            await ApplyFiltersAsync();
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Failed to load actioned resource onboardings.");

            _onboardingItems.Clear();
            _filteredOnboardingItems.Clear();

            await ShowToastAsync("Load Failed", ex.Message, "e-toast-danger");
        }
    }

    protected async Task LoadPendingApprovalsAsync()
    {
        try
        {
            var rows = await ApprovalService.GetPendingForCurrentApproverAsync();

            _pendingItems = rows.ToList();
            await ApplyFiltersAsync();
        }
        catch (UnauthorizedAccessException ex)
        {
            Logger.LogWarning(ex, "Current user is not authorized to load pending onboarding approvals.");

            _pendingItems.Clear();
            _filteredPendingItems.Clear();

            await ShowToastAsync("Access Denied", ex.Message, "e-toast-warning");
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Failed to load pending onboarding approvals.");

            _pendingItems.Clear();
            _filteredPendingItems.Clear();

            await ShowToastAsync("Load Failed", ex.Message, "e-toast-danger");
        }
    }

    protected async Task OnSearchChangedAsync(string value)
    {
        _searchText = value;
        await ApplyFiltersAsync();
    }

    protected async Task OnSearchInputAsync(InputEventArgs args)
    {
        _searchText = args?.Value?.ToString();
        await ApplyFiltersAsync();
    }

    protected async void DateRangeChanged(RangePickerEventArgs<DateTime?> args)
    {
        _startDate = args?.StartDate;
        _endDate = args?.EndDate;

        await ApplyFiltersAsync();
    }
    protected async Task OpenReviewDialogAsync(ResourceOnboardingApprovalListItem item,bool canAction)
    {
        ArgumentNullException.ThrowIfNull(item);

        var parameters = new DialogParameters
        {
            [nameof(ResourceOnboardingApprovalReviewDialog.RequestNo)] = item.RequestNo,
            [nameof(ResourceOnboardingApprovalReviewDialog.ResourceId)] = item.ResourceId,
            [nameof(ResourceOnboardingApprovalReviewDialog.CanAction)] = canAction
        };

        var options = new DialogOptions
        {
            CloseButton = false,
            FullWidth = true,
            MaxWidth = MaxWidth.ExtraLarge,
            BackdropClick = false,
            CloseOnEscapeKey = false
        };

        var dialog = await DialogService.ShowAsync<ResourceOnboardingApprovalReviewDialog>(
            string.Empty,
            parameters,
            options);

        var result = await dialog.Result;

        if (!result.Canceled)
        {
            await LoadApprovalPageAsync();
        }
    }

    protected static string DisplayValue(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "Pending";

        return value.Trim() switch
        {
            "0" => "Pending",
            "1" => "Approved",
            "2" => "Rejected",
            "New" => "Pending",
            _ => value.Trim()
        };
    }

    protected static string FormatDate(DateTime? date)
    {
        return date.HasValue
            ? date.Value.ToString("yyyy-MM-dd HH:mm")
            : "-";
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

    private Task ApplyFiltersAsync()
    {
        _filteredOnboardingItems = ApplyCommonFilters(_onboardingItems)
            .OrderByDescending(x => x.RequestDate)
            .ThenByDescending(x => x.ResourceId)
            .ToList();

        _filteredPendingItems = ApplyCommonFilters(_pendingItems)
            .OrderByDescending(x => x.RequestDate)
            .ThenByDescending(x => x.ResourceId)
            .ToList();

        StateHasChanged();

        return Task.CompletedTask;
    }

    private IEnumerable<ResourceOnboardingApprovalListItem> ApplyCommonFilters(
        IEnumerable<ResourceOnboardingApprovalListItem> source)
    {
        var query = source ?? Enumerable.Empty<ResourceOnboardingApprovalListItem>();

        if (!string.IsNullOrWhiteSpace(_searchText))
        {
            var term = _searchText.Trim();

            query = query.Where(x =>
                x.ResourceId.ToString().Contains(term, StringComparison.OrdinalIgnoreCase) ||
                (!string.IsNullOrWhiteSpace(x.RequestNo) &&
                 x.RequestNo.Contains(term, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrWhiteSpace(x.DisplayName) &&
                 x.DisplayName.Contains(term, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrWhiteSpace(x.WorkflowCode) &&
                 x.WorkflowCode.Contains(term, StringComparison.OrdinalIgnoreCase)));
        }

        if (_startDate.HasValue)
        {
            query = query.Where(x =>
                x.RequestDate.HasValue &&
                x.RequestDate.Value.Date >= _startDate.Value.Date);
        }

        if (_endDate.HasValue)
        {
            query = query.Where(x =>
                x.RequestDate.HasValue &&
                x.RequestDate.Value.Date <= _endDate.Value.Date);
        }

        return query;
    }

    private void ClearAllLists()
    {
        _onboardingItems.Clear();
        _pendingItems.Clear();
        _filteredOnboardingItems.Clear();
        _filteredPendingItems.Clear();
    }
    protected async Task OpenWorkflowTrailDialogAsync(ResourceOnboardingApprovalListItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        var parameters = new DialogParameters
        {
            [nameof(ResourceOnboardingWorkflowTrailDialog.RequestNo)] = item.RequestNo,
            [nameof(ResourceOnboardingWorkflowTrailDialog.ResourceId)] = item.ResourceId,
            [nameof(ResourceOnboardingWorkflowTrailDialog.WorkflowCode)] = item.WorkflowCode
        };

        var options = new DialogOptions
        {
            CloseButton = false,
            FullWidth = true,
            MaxWidth = MaxWidth.Medium,
            BackdropClick = false,
            CloseOnEscapeKey = true
        };

        await DialogService.ShowAsync<ResourceOnboardingWorkflowTrailDialog>(
            string.Empty,
            parameters,
            options);
    }

}