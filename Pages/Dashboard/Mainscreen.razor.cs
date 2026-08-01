using Microsoft.AspNetCore.Components;
using SmartHouse.Modules.Dashboard.Dtos;
using SmartHouse.Modules.Dashboard.Interface;
using SmartHouse.Modules.Security.Authorization.Rights.Models;
using SmartHouse.Modules.Security.Authorization.Rights.Services;
using SmartHouse.Modules.Security.Database.Interface;
using Syncfusion.Blazor.DropDowns;
using Syncfusion.Blazor.Notifications;

namespace SmartHouse.Pages.Dashboard;

public class MainScreenBase : ComponentBase
{
    [Inject] protected IProjectDashboardService DashboardService { get; set; } = default!;
    [Inject] protected IDapperExecutor Db { get; set; } = default!;
    [Inject] protected ILogger<MainScreenBase> Logger { get; set; } = default!;
    [Inject] protected MudBlazor.IDialogService DialogService { get; set; } = default!;
    [Inject] protected PermissionHelper _permissionHelper { get; set; } = default!;
    protected SfToast? _toast;
    protected bool _canViewFullDashboard;
    protected bool _isResourceDashboard;
    protected bool _isLoading = true;
    protected string? _selectedProjectCode;

    protected ProjectDashboardView? _dashboard;
    protected List<DashboardProjectOption> _projectOptions = new();

    protected override async Task OnInitializedAsync()
    {
        _canViewFullDashboard = await _permissionHelper.HasPermissionAsync("dashboard",UserAccessRight.View);
        _isResourceDashboard = !_canViewFullDashboard;

        if (_canViewFullDashboard)
        {
            await LoadProjectOptionsAsync();
        }
        else
        {
            _projectOptions.Clear();
            _selectedProjectCode = null;
        }

        await LoadDashboardAsync();
    }

    protected async Task RefreshAsync()
    {
        await LoadDashboardAsync();
    }
    protected async Task OpenProjectBudgetDrilldownAsync()
    {
        var parameters = new MudBlazor.DialogParameters
        {
            ["ProjectCode"] = string.IsNullOrWhiteSpace(_selectedProjectCode)
                ? null
                : _selectedProjectCode
        };

        var options = new MudBlazor.DialogOptions
        {
            MaxWidth = MudBlazor.MaxWidth.Large,
            FullWidth = true,
            CloseOnEscapeKey = true,
            BackdropClick = false
        };

        await DialogService.ShowAsync<ProjectBudgetDrilldownDialog>(
            "",
            parameters,
            options);
    }
    protected async Task OnProjectChangedAsync(ChangeEventArgs<string, DashboardProjectOption> args)
    {
        _selectedProjectCode = string.IsNullOrWhiteSpace(args?.Value)
            ? null
            : args.Value.Trim();

        await LoadDashboardAsync();
    }
    protected double GetResourceWorkloadZoomFactor()
    {
        const double visibleResourceCount = 4;

        if (_dashboard?.ResourceWorkload is null || _dashboard.ResourceWorkload.Count <= visibleResourceCount)
            return 1;

        return visibleResourceCount / _dashboard.ResourceWorkload.Count;
    }
    private async Task LoadDashboardAsync()
    {
        try
        {
            _isLoading = true;

            _dashboard = _canViewFullDashboard
                ? await DashboardService.GetDashboardAsync(_selectedProjectCode)
                : await DashboardService.GetResourceDashboardAsync();
            if (_dashboard is null)
            {
                await ShowToastAsync(
                    "Dashboard",
                    "Dashboard data could not be loaded.",
                    "e-toast-warning");
            }
        }
        catch (Exception ex)
        {
            Logger.LogError(
                ex,
                "Failed to load dashboard. ProjectCode: {ProjectCode}",
                _selectedProjectCode ?? "ALL");

            await ShowToastAsync(
                "Dashboard Load Failed",
                ex.Message,
                "e-toast-danger");
        }
        finally
        {
            _isLoading = false;
        }
    }
    private static string ResolveDashboardColor(string? label)
    {
        var value = label?.Trim().ToLowerInvariant() ?? string.Empty;

        return value switch
        {
            "active" => "#22c55e",
            "completed" or "complete" or "closed" => "#10b981",
            "in progress" or "started" => "#3b82f6",
            "inactive" or "not started" or "pending" => "#f59e0b",
            "delayed" or "at risk" or "critical" => "#ef4444",
            "watching" or "warning" => "#f97316",
            "healthy" => "#22c55e",
            "project budget" => "#7c3aed",
            "estimated task cost" => "#0ea5e9",
            "actual task cost" => "#f97316",
            _ => "#64748b"
        };
    }
    private async Task LoadProjectOptionsAsync()
    {
        try
        {
            const string sql = """
                SELECT
                    projectid AS ProjectCode,
                    projectname AS ProjectName
                FROM projects
                ORDER BY projectid;
                """;

            var rows = await Db.QueryAsync<DashboardProjectOption>(sql, new { });

            _projectOptions = rows.ToList();

            _projectOptions.Insert(0, new DashboardProjectOption
            {
                ProjectCode = string.Empty,
                ProjectName = "All Projects"
            });

            _selectedProjectCode = string.Empty;
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Failed to load dashboard project filter options.");

            _projectOptions = new List<DashboardProjectOption>
            {
                new()
                {
                    ProjectCode = string.Empty,
                    ProjectName = "All Projects"
                }
            };

            _selectedProjectCode = string.Empty;
        }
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
}

public sealed class DashboardProjectOption
{
    public string ProjectCode { get; set; } = string.Empty;
    public string ProjectName { get; set; } = string.Empty;

    public string DisplayText =>
        string.IsNullOrWhiteSpace(ProjectCode)
            ? ProjectName
            : $"{ProjectCode} - {ProjectName}";
}

public sealed class DashboardPanel : ComponentBase
{
    [Parameter] public string Title { get; set; } = string.Empty;
    [Parameter] public string IconCss { get; set; } = string.Empty;
    [Parameter] public RenderFragment? ChildContent { get; set; }
    [Parameter] public string CssClass { get; set; } = string.Empty;

   
    protected override void BuildRenderTree(Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder builder)
    {
        var sequence = 0;

        builder.OpenElement(sequence++, "div");
        builder.AddAttribute(sequence++, "class",
            $"dashboard-panel {CssClass}".Trim());

        builder.OpenElement(sequence++, "div");
        builder.AddAttribute(sequence++, "class", "dashboard-panel-header");

        builder.OpenElement(sequence++, "i");
        builder.AddAttribute(sequence++, "class", IconCss);
        builder.CloseElement();

        builder.OpenElement(sequence++, "span");
        builder.AddContent(sequence++, Title);
        builder.CloseElement();

        builder.CloseElement();

        builder.OpenElement(sequence++, "div");
        builder.AddAttribute(sequence++, "class", "dashboard-panel-body");
        builder.AddContent(sequence++, ChildContent);
        builder.CloseElement();

        builder.CloseElement();
    }
}