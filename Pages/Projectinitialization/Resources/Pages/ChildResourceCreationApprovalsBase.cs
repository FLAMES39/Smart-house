using Microsoft.AspNetCore.Components;
using MudBlazor;
using SmartHouse.Pages.Projectinitialization.Resources.Dtos;
using SmartHouse.Pages.Projectinitialization.Resources.Interfaces;
using Syncfusion.Blazor.Inputs;
using Syncfusion.Blazor.Notifications;

namespace SmartHouse.Pages.Projectinitialization.Resources.Pages;

public class ChildResourceCreationApprovalsBase : ComponentBase
{
    [Inject] protected IChildResourceCreationApprovalService ApprovalService { get; set; } = default!;
    [Inject] protected IDialogService DialogService { get; set; } = default!;
    [Inject] protected ILogger<ChildResourceCreationApprovalsBase> Logger { get; set; } = default!;

    protected SfToast? _toast;
    protected bool _isLoading = true;

    protected List<ChildResourceCreationListItem> _allItems = new();
    protected List<ChildResourceCreationListItem> _pendingItems = new();
    protected List<ChildResourceCreationListItem> _filteredAllItems = new();
    protected List<ChildResourceCreationListItem> _filteredPendingItems = new();

    protected string? _searchText;
    protected int _selectedTab;

    protected override async Task OnInitializedAsync()
    {
        await LoadPageAsync();
    }

    protected async Task LoadPageAsync()
    {
        try
        {
            _isLoading = true;

            var allTask = ApprovalService.GetRequestsForCurrentApproverAsync();
            var pendingTask = ApprovalService.GetPendingForCurrentApproverAsync();

            await Task.WhenAll(allTask, pendingTask);

            _allItems = allTask.Result.ToList();
            _pendingItems = pendingTask.Result.ToList();

            ApplyFilters();
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Failed to load child resource creation approvals.");

            _allItems.Clear();
            _pendingItems.Clear();
            _filteredAllItems.Clear();
            _filteredPendingItems.Clear();

            await ShowToastAsync("Load Failed", ex.Message, "e-toast-danger");
        }
        finally
        {
            _isLoading = false;
        }
    }

    protected async Task OnSearchInputAsync(InputEventArgs args)
    {
        _searchText = args?.Value?.ToString();
        ApplyFilters();
        await InvokeAsync(StateHasChanged);
    }

    protected async Task OpenReviewDialogAsync(
        ChildResourceCreationListItem item,
        bool canAction)
    {
        var parameters = new DialogParameters
        {
            [nameof(ChildResourceCreationReviewDialog.RequestNo)] = item.RequestNo,
            [nameof(ChildResourceCreationReviewDialog.ResourceId)] = item.ResourceId,
            [nameof(ChildResourceCreationReviewDialog.CanAction)] = canAction
        };

        var options = new DialogOptions
        {
            CloseButton = false,
            FullWidth = true,
            MaxWidth = MaxWidth.Medium,
            BackdropClick = false,
            CloseOnEscapeKey = false
        };

        var dialog = await DialogService.ShowAsync<ChildResourceCreationReviewDialog>(
            string.Empty,
            parameters,
            options);

        var result = await dialog.Result;

        if (!result.Canceled)
            await LoadPageAsync();
    }

    protected static string DisplayValue(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? "-"
            : value.Trim();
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

    private void ApplyFilters()
    {
        _filteredAllItems = ApplyCommonFilters(_allItems).ToList();
        _filteredPendingItems = ApplyCommonFilters(_pendingItems).ToList();
    }

    private IEnumerable<ChildResourceCreationListItem> ApplyCommonFilters(
        IEnumerable<ChildResourceCreationListItem> source)
    {
        var query = source ?? Enumerable.Empty<ChildResourceCreationListItem>();

        if (!string.IsNullOrWhiteSpace(_searchText))
        {
            var term = _searchText.Trim();

            query = query.Where(x =>
                x.ResourceId.ToString().Contains(term, StringComparison.OrdinalIgnoreCase) ||
                (!string.IsNullOrWhiteSpace(x.RequestNo) &&
                 x.RequestNo.Contains(term, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrWhiteSpace(x.ResourceName) &&
                 x.ResourceName.Contains(term, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrWhiteSpace(x.RequestedByName) &&
                 x.RequestedByName.Contains(term, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrWhiteSpace(x.ProjectCode) &&
                 x.ProjectCode.Contains(term, StringComparison.OrdinalIgnoreCase)));
        }

        return query
            .OrderByDescending(x => x.RequestDate)
            .ThenByDescending(x => x.ResourceId);
    }
}