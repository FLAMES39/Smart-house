using SmartHouse.Modules.Dashboard.Dtos;
using SmartHouse.Modules.Dashboard.Interface;
using SmartHouse.Modules.Security.Database.Interface;
using SmartHouse.Modules.Security.Identity.Claims;
using SmartHouse.Pages.Projectinitialization.Projects.Interface;
using SmartHouse.Pages.Projectinitialization.Resources.Dtos;
using SmartHouse.Pages.Projectinitialization.Resources.Interfaces;
using Syncfusion.Drawing;
using Syncfusion.XlsIO;
using System.Globalization;

namespace SmartHouse.Pages.Dashboard.Services;

public sealed class ProjectDashboardService : IProjectDashboardService
{
    private readonly IDapperExecutor _db;
    private readonly ILogger<ProjectDashboardService> _logger;
    private readonly IProjectContextService _projectContextService;
    private readonly ICurrentUserService _currentUserService;
    private readonly IResourceScopeResolver _resourceScopeResolver;
    public ProjectDashboardService(
        IDapperExecutor db, IProjectContextService projectContextService, ICurrentUserService currentUserService, IResourceScopeResolver resourceScopeResolver,
        ILogger<ProjectDashboardService> logger)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _currentUserService = currentUserService ?? throw new ArgumentNullException(nameof(currentUserService));
        _resourceScopeResolver = resourceScopeResolver ?? throw new ArgumentNullException(nameof(resourceScopeResolver));
        _projectContextService = projectContextService ?? throw new ArgumentNullException(nameof(projectContextService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<ProjectDashboardView> GetDashboardAsync(string? projectCode = null,CancellationToken cancellationToken = default)
    {
        //var normalizedProjectCode = NormalizeProjectCode(projectCode);
        var normalizedProjectCode = await ResolveDashboardProjectCodeAsync(projectCode,cancellationToken);
        try
        {
            var projectSummary = await LoadProjectSummaryAsync(normalizedProjectCode, cancellationToken);
            var taskSummary = await LoadTaskSummaryAsync(normalizedProjectCode, cancellationToken);
            var resourceSummary = await LoadResourceSummaryAsync(normalizedProjectCode, cancellationToken);

            var view = new ProjectDashboardView
            {
                TotalBudget = projectSummary.TotalBudget,
                TotalTaskCost = taskSummary.TotalBaselineCost,
                AverageProgress = taskSummary.AverageProgress,

                ProjectHealth = await LoadProjectHealthAsync(normalizedProjectCode, cancellationToken),
                ProjectStatus = await LoadProjectStatusAsync(normalizedProjectCode, cancellationToken),
                TaskStatus = await LoadTaskStatusAsync(normalizedProjectCode, cancellationToken),
                ResourceWorkload = await LoadResourceWorkloadAsync(normalizedProjectCode, cancellationToken),
                CostSummary = BuildCostSummary(projectSummary, taskSummary, resourceSummary),
                CostVariance = await LoadCostVarianceAsync(normalizedProjectCode, cancellationToken),
                UpcomingTasks = await LoadUpcomingTasksAsync(normalizedProjectCode, cancellationToken)
            };

            view.Kpis = BuildKpis(projectSummary, taskSummary, resourceSummary);

            return view;
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to load project dashboard. ProjectCode: {ProjectCode}",
                normalizedProjectCode ?? "ALL");

            throw;
        }
    }
    //public async Task<ProjectDashboardView> GetResourceDashboardAsync(
    //CancellationToken cancellationToken = default)
    //{
    //    var currentUser = await _currentUserService.GetCurrentUserAsync(cancellationToken);

    //    if (!currentUser.IsAuthenticated || !currentUser.HasUser)
    //        throw new UnauthorizedAccessException("The current user is not authenticated.");

    //    if (!int.TryParse(currentUser.UserId, out var resourceId))
    //        throw new InvalidOperationException("Current user id must be numeric because it links to resources.resourceid.");

    //    try
    //    {
    //        var summary = await LoadResourceDashboardSummaryAsync(resourceId, cancellationToken);

    //        var view = new ProjectDashboardView
    //        {
    //            TotalBudget = summary.ResourceBudget,
    //            TotalTaskCost = summary.EstimatedCost,
    //            AverageProgress = summary.AverageProgress,

    //            ProjectHealth = await LoadResourceProjectHealthAsync(resourceId, cancellationToken),
    //            ProjectStatus = await LoadResourceProjectStatusAsync(resourceId, cancellationToken),
    //            TaskStatus = await LoadResourceTaskStatusAsync(resourceId, cancellationToken),
    //            ResourceWorkload = await LoadSingleResourceWorkloadAsync(resourceId, cancellationToken),
    //            CostSummary = BuildResourceCostSummary(summary),
    //            CostVariance = await LoadResourceCostVarianceAsync(resourceId, cancellationToken),
    //            UpcomingTasks = await LoadResourceUpcomingTasksAsync(resourceId, cancellationToken)
    //        };

    //        view.Kpis = BuildResourceKpis(summary);

    //        return view;
    //    }
    //    catch (Exception ex)
    //    {
    //        _logger.LogError(
    //            ex,
    //            "Failed to load resource dashboard. ResourceId: {ResourceId}",
    //            resourceId);

    //        throw;
    //    }
    //}
    public async Task<ProjectDashboardView> GetResourceDashboardAsync(
    CancellationToken cancellationToken = default)
    {
        var scope = await _resourceScopeResolver.ResolveAsync(cancellationToken);

        if (!scope.IsAuthenticated)
            throw new UnauthorizedAccessException("The current user is not authenticated.");

        if (!scope.HasResource || scope.VisibleResourceIds.Count == 0)
            return new ProjectDashboardView();

        var summary = await LoadResourceDashboardSummaryAsync(
            scope.VisibleResourceIds,
            cancellationToken);

        var view = new ProjectDashboardView
        {
            TotalBudget = summary.ResourceBudget,
            TotalTaskCost = summary.EstimatedCost,
            AverageProgress = summary.AverageProgress,

            ProjectHealth = await LoadResourceProjectHealthAsync(scope.VisibleResourceIds, cancellationToken),
            ProjectStatus = await LoadResourceProjectStatusAsync(scope.VisibleResourceIds, cancellationToken),
            TaskStatus = await LoadResourceTaskStatusAsync(scope.VisibleResourceIds, cancellationToken),
            ResourceWorkload = await LoadResourceTeamWorkloadAsync(scope.VisibleResourceIds, cancellationToken),
            CostSummary = BuildResourceCostSummary(summary),
            CostVariance = await LoadResourceCostVarianceAsync(scope.VisibleResourceIds, cancellationToken),
            UpcomingTasks = await LoadResourceUpcomingTasksAsync(scope.VisibleResourceIds, cancellationToken)
        };

        view.Kpis = BuildResourceKpis(summary, scope);

        return view;
    }
    private async Task<string?> ResolveDashboardProjectCodeAsync(string? projectCode,CancellationToken cancellationToken)
    {
        var explicitProjectCode = NormalizeProjectCode(projectCode);

        if (!string.IsNullOrWhiteSpace(explicitProjectCode))
            return explicitProjectCode;

        var context = await _projectContextService.GetCurrentProjectAsync(cancellationToken);

        if (context.HasProject)
            return context.IsAllProjects ? null : context.ProjectId;

        var currentUser = await _currentUserService.GetCurrentUserAsync(cancellationToken);

        if (!currentUser.IsAuthenticated || !currentUser.HasUser)
            return null;

        const string sql = """
            SELECT projectcode
            FROM resources
            WHERE resourceid = @ResourceId
              AND COALESCE(projectcode, '') <> ''
            ORDER BY autonumber DESC
            LIMIT 1;
            """;

        var assignedProjectCode = await _db.QueryFirstOrDefaultAsync<string>(
            sql,
            new { ResourceId = currentUser.UserId },
            cancellationToken: cancellationToken);

        return string.IsNullOrWhiteSpace(assignedProjectCode)
            ? null
            : assignedProjectCode.Trim();
    }
    private async Task<List<ProjectDashboardChartPoint>> LoadCostVarianceAsync(string? projectCode,CancellationToken cancellationToken)
    {
        const string sql = """
        SELECT
            COALESCE(NULLIF(TRIM(name), ''), CONCAT('Task ', id)) AS Label,
            CASE
                WHEN COALESCE(baselinecost, 0) = 0 THEN 0
                ELSE ROUND((((COALESCE(cost, 0) + COALESCE(additionalcost, 0)) - COALESCE(baselinecost, 0)) / COALESCE(baselinecost, 0)) * 100, 2)
            END AS Value
        FROM tasks
        WHERE (@ProjectCode IS NULL OR projectid = @ProjectCode)
        ORDER BY ABS(
            CASE
                WHEN COALESCE(baselinecost, 0) = 0 THEN 0
                ELSE (((COALESCE(cost, 0) + COALESCE(additionalcost, 0)) - COALESCE(baselinecost, 0)) / COALESCE(baselinecost, 0)) * 100
            END
        ) DESC
        LIMIT 6;
        """;

        var rows = await _db.QueryAsync<ProjectDashboardChartPoint>(
            sql,
            new { ProjectCode = projectCode },
            cancellationToken: cancellationToken);

        return rows
            .Where(x => !string.IsNullOrWhiteSpace(x.Label))
            .Select(x =>
            {
                x.Color = x.Value >= 0
                    ? "#dc2626"
                    : "#16a34a";

                return x;
            })
            .ToList();
    }
    private async Task<ProjectSummaryRow> LoadProjectSummaryAsync(string? projectCode,CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                COUNT(*) AS TotalProjects,
                COALESCE(SUM(COALESCE(projectbudget, 0)), 0) AS TotalBudget,
                COALESCE(AVG(
                    CASE
                        WHEN CAST(COALESCE(progress, 0) AS CHAR) REGEXP '^-?[0-9]+(\\.[0-9]+)?$'
                        THEN CAST(progress AS DECIMAL(18,2))
                        ELSE 0
                    END
                ), 0) AS AverageProgress,
                COALESCE(SUM(CASE WHEN LOWER(COALESCE(status, '')) = 'active' THEN 1 ELSE 0 END), 0) AS ActiveProjects,
                COALESCE(SUM(CASE WHEN LOWER(COALESCE(status, '')) = 'inactive' THEN 1 ELSE 0 END), 0) AS InactiveProjects,
                COALESCE(SUM(CASE WHEN LOWER(COALESCE(status, '')) IN ('completed', 'complete', 'closed') THEN 1 ELSE 0 END), 0) AS CompletedProjects
            FROM projects
            WHERE (@ProjectCode IS NULL OR projectid = @ProjectCode);
            """;

        return await _db.QueryFirstOrDefaultAsync<ProjectSummaryRow>(
            sql,
            new { ProjectCode = projectCode },
            cancellationToken: cancellationToken)
            ?? new ProjectSummaryRow();
    }

    private async Task<TaskSummaryRow> LoadTaskSummaryAsync(string? projectCode,CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                COUNT(*) AS TotalTasks,
                COALESCE(SUM(COALESCE(baselinecost, 0)), 0) AS TotalBaselineCost,
                COALESCE(SUM(COALESCE(cost, 0) + COALESCE(additionalcost, 0)), 0) AS TotalActualCost,
                COALESCE(SUM(COALESCE(work, 0)), 0) AS TotalWork,
                COALESCE(SUM(COALESCE(duration, 0)), 0) AS TotalDuration,
                COALESCE(AVG(
                    CASE
                        WHEN CAST(COALESCE(progress, 0) AS CHAR) REGEXP '^-?[0-9]+(\\.[0-9]+)?$'
                        THEN CAST(progress AS DECIMAL(18,2))
                        ELSE 0
                    END
                ), 0) AS AverageProgress,
                COALESCE(SUM(CASE WHEN LOWER(COALESCE(status, '')) IN ('completed', 'complete', 'closed') THEN 1 ELSE 0 END), 0) AS CompletedTasks,
                COALESCE(SUM(CASE WHEN LOWER(COALESCE(status, '')) IN ('in progress', 'active', 'started') THEN 1 ELSE 0 END), 0) AS ActiveTasks,
                COALESCE(SUM(CASE WHEN LOWER(COALESCE(status, '')) IN ('not started', 'pending') THEN 1 ELSE 0 END), 0) AS NotStartedTasks,
                COALESCE(SUM(CASE WHEN enddate IS NOT NULL AND enddate < CURDATE()
                    AND LOWER(COALESCE(status, '')) NOT IN ('completed', 'complete', 'closed') THEN 1 ELSE 0 END), 0) AS DelayedTasks
            FROM tasks
            WHERE (@ProjectCode IS NULL OR projectid = @ProjectCode);
            """;

        return await _db.QueryFirstOrDefaultAsync<TaskSummaryRow>(
            sql,
            new { ProjectCode = projectCode },
            cancellationToken: cancellationToken)
            ?? new TaskSummaryRow();
    }

    private async Task<ResourceSummaryRow> LoadResourceSummaryAsync(
        string? projectCode,
        CancellationToken cancellationToken)
    {
        const string sql = """
        SELECT
            COUNT(*) AS TotalResources,

            COALESCE(SUM(CASE 
                WHEN LOWER(COALESCE(r.resourceavailability, '')) = 'available' THEN 1 
                ELSE 0 
            END), 0) AS AvailableResources,

            COALESCE(SUM(CASE 
                WHEN LOWER(COALESCE(r.resourceavailability, '')) IN ('booked', 'allocated') THEN 1 
                ELSE 0 
            END), 0) AS BookedResources,

            COALESCE(SUM(CASE 
                WHEN LOWER(COALESCE(r.resourcestatus, '')) = 'active' THEN 1 
                ELSE 0 
            END), 0) AS ActiveResources,

            COALESCE(SUM(
                CASE
                    WHEN CAST(COALESCE(r.resourcecost, 0) AS CHAR) REGEXP '^-?[0-9]+(\\.[0-9]+)?$'
                    THEN CAST(r.resourcecost AS DECIMAL(18,2))
                    ELSE 0
                END
            ), 0) AS TotalResourceCost,

            COALESCE((
                SELECT SUM(
                    (
                        CASE
                            WHEN CAST(COALESCE(r2.resourcecost, 0) AS CHAR) REGEXP '^-?[0-9]+(\\.[0-9]+)?$'
                            THEN CAST(r2.resourcecost AS DECIMAL(18,2))
                            ELSE 0
                        END
                    )
                    *
                    (
                        CASE
                            WHEN CAST(COALESCE(a.Unit, 0) AS CHAR) REGEXP '^-?[0-9]+(\\.[0-9]+)?$'
                            THEN CAST(a.Unit AS DECIMAL(18,2))
                            ELSE 0
                        END
                    ) / 100
                )
                FROM assignments a
                INNER JOIN resources r2
                    ON r2.resourceid = a.ResourceId
                LEFT JOIN tasks t
                    ON t.id = a.TaskId
                WHERE @ProjectCode IS NULL
                   OR a.ProjectCode = @ProjectCode
                   OR r2.projectcode = @ProjectCode
                   OR t.projectid = @ProjectCode
            ), 0) AS TotalResourceAllocationCost

        FROM resources r
        WHERE (@ProjectCode IS NULL OR r.projectcode = @ProjectCode);
        """;

        return await _db.QueryFirstOrDefaultAsync<ResourceSummaryRow>(
            sql,
            new { ProjectCode = projectCode },
            cancellationToken: cancellationToken)
            ?? new ResourceSummaryRow();
    }

    private async Task<List<ProjectDashboardChartPoint>> LoadProjectStatusAsync(string? projectCode,CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                COALESCE(NULLIF(TRIM(status), ''), 'Unspecified') AS Label,
                COUNT(*) AS Value
            FROM projects
            WHERE (@ProjectCode IS NULL OR projectid = @ProjectCode)
            GROUP BY COALESCE(NULLIF(TRIM(status), ''), 'Unspecified')
            ORDER BY Value DESC, Label;
            """;

        return await QueryChartPointsAsync(sql, new { ProjectCode = projectCode }, cancellationToken);
    }

    private async Task<List<ProjectDashboardChartPoint>> LoadTaskStatusAsync(string? projectCode,CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                COALESCE(NULLIF(TRIM(status), ''), 'Unspecified') AS Label,
                COUNT(*) AS Value
            FROM tasks
            WHERE (@ProjectCode IS NULL OR projectid = @ProjectCode)
            GROUP BY COALESCE(NULLIF(TRIM(status), ''), 'Unspecified')
            ORDER BY Value DESC, Label;
            """;

        return await QueryChartPointsAsync(sql, new { ProjectCode = projectCode }, cancellationToken);
    }

    private async Task<List<ProjectDashboardChartPoint>> LoadProjectHealthAsync(string? projectCode,CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                Health AS Label,
                COUNT(*) AS Value
            FROM
            (
                SELECT
                    CASE
                        WHEN enddate IS NOT NULL
                             AND enddate < CURDATE()
                             AND LOWER(COALESCE(status, '')) NOT IN ('completed', 'complete', 'closed')
                            THEN 'Delayed'
                        WHEN CAST(COALESCE(progress, 0) AS CHAR) REGEXP '^-?[0-9]+(\\.[0-9]+)?$'
                             AND CAST(progress AS DECIMAL(18,2)) >= 80
                            THEN 'Healthy'
                        WHEN CAST(COALESCE(progress, 0) AS CHAR) REGEXP '^-?[0-9]+(\\.[0-9]+)?$'
                             AND CAST(progress AS DECIMAL(18,2)) BETWEEN 40 AND 79.99
                            THEN 'Watching'
                        ELSE 'At Risk'
                    END AS Health
                FROM projects
                WHERE (@ProjectCode IS NULL OR projectid = @ProjectCode)
            ) x
            GROUP BY Health
            ORDER BY Value DESC, Health;
            """;

        return await QueryChartPointsAsync(sql, new { ProjectCode = projectCode }, cancellationToken);
    }

    private async Task<List<ResourceWorkloadPoint>> LoadResourceWorkloadAsync(
        string? projectCode,
        CancellationToken cancellationToken)
    {
        const string sql = """
        SELECT
            COALESCE(NULLIF(TRIM(r.resourcename), ''), CONCAT('Resource ', r.resourceid)) AS ResourceName,

            ROUND(SUM(
                COALESCE(a.Unit, 0) *
                (
                    1 - (
                        CASE
                            WHEN CAST(COALESCE(t.progress, 0) AS CHAR) REGEXP '^-?[0-9]+(\\.[0-9]+)?$'
                            THEN LEAST(GREATEST(CAST(t.progress AS DECIMAL(18,2)), 0), 100) / 100
                            ELSE 0
                        END
                    )
                )
            ), 2) AS RemainingWeighted,

            ROUND(SUM(
                COALESCE(a.Unit, 0) *
                (
                    CASE
                        WHEN CAST(COALESCE(t.progress, 0) AS CHAR) REGEXP '^-?[0-9]+(\\.[0-9]+)?$'
                        THEN LEAST(GREATEST(CAST(t.progress AS DECIMAL(18,2)), 0), 100) / 100
                        ELSE 0
                    END
                )
            ), 2) AS CompletedWeighted,

            ROUND(SUM(COALESCE(a.Unit, 0)), 2) AS TotalAllocated

        FROM assignments a
        INNER JOIN resources r
            ON r.resourceid = a.ResourceId
        INNER JOIN tasks t
            ON t.id = a.TaskId
        WHERE (@ProjectCode IS NULL OR a.ProjectCode = @ProjectCode OR t.projectid = @ProjectCode)
        GROUP BY r.resourceid, r.resourcename
        HAVING TotalAllocated > 0
        ORDER BY TotalAllocated DESC, ResourceName
        LIMIT 10;
        """;

        var rows = await _db.QueryAsync<ResourceWorkloadPoint>(
            sql,
            new { ProjectCode = projectCode },
            cancellationToken: cancellationToken);

        return rows.ToList();
    }
    public async Task<ProjectBudgetDrilldownView> GetProjectBudgetDrilldownAsync(string? projectCode = null,CancellationToken cancellationToken = default)
    {
        var normalizedProjectCode = NormalizeProjectCode(projectCode);

        const string sql = """
            SELECT
                p.projectid AS ProjectId,
                COALESCE(p.projectname, '') AS ProjectName,
                CAST(COALESCE(t.id, '') AS CHAR) AS TaskId,
                COALESCE(t.name, '') AS TaskName,
                COALESCE(r.resourcename, '') AS ResourceName,
                COALESCE(p.projectbudget, 0) AS ProjectBudget,
                COALESCE(t.baselinecost, 0) AS EstimatedTaskCost,
                COALESCE(t.cost, 0) AS BaseTaskCost,
                COALESCE(t.additionalcost, 0) AS AdditionalCost,

                COALESCE(
                    (
                        CASE
                            WHEN CAST(COALESCE(r.resourcecost, 0) AS CHAR) REGEXP '^-?[0-9]+(\\.[0-9]+)?$'
                            THEN CAST(r.resourcecost AS DECIMAL(18,2))
                            ELSE 0
                        END
                        *
                        CASE
                            WHEN CAST(COALESCE(a.Unit, 0) AS CHAR) REGEXP '^-?[0-9]+(\\.[0-9]+)?$'
                            THEN CAST(a.Unit AS DECIMAL(18,2))
                            ELSE 0
                        END
                    ) / 100
                , 0) AS ResourceAllocationCost,

                CASE
                    WHEN CAST(COALESCE(t.progress, 0) AS CHAR) REGEXP '^-?[0-9]+(\\.[0-9]+)?$'
                    THEN CAST(t.progress AS DECIMAL(18,2))
                    ELSE 0
                END AS Progress,

                COALESCE(t.status, '') AS Status

            FROM projects p
            LEFT JOIN tasks t
                ON t.projectid = p.projectid
            LEFT JOIN assignments a
                ON a.TaskId = t.id
            LEFT JOIN resources r
                ON r.resourceid = a.ResourceId
            WHERE (@ProjectCode IS NULL OR p.projectid = @ProjectCode)
            ORDER BY p.projectname, t.name, r.resourcename;
            """;

        var rows = (await _db.QueryAsync<ProjectBudgetBreakdownRow>(
            sql,
            new { ProjectCode = normalizedProjectCode },
            cancellationToken: cancellationToken)).ToList();

        var totalBudget = rows
            .GroupBy(x => x.ProjectId)
            .Sum(g => g.Max(x => x.ProjectBudget));

        var estimatedCost = rows
            .GroupBy(x => x.TaskId)
            .Sum(g => g.Max(x => x.EstimatedTaskCost));

        var actualTaskCost = rows
            .GroupBy(x => x.TaskId)
            .Sum(g => g.Max(x => x.ActualTaskCost));

        var resourceCost = rows.Sum(x => x.ResourceAllocationCost);
        var actualCost = actualTaskCost + resourceCost;

        return new ProjectBudgetDrilldownView
        {
            TotalBudget = totalBudget,
            EstimatedCost = estimatedCost,
            ActualCost = actualCost,
            WorkbookBytes = BuildProjectBudgetWorkbook(rows)
        };
    }
    private static byte[] BuildProjectBudgetWorkbook(IReadOnlyList<ProjectBudgetBreakdownRow> rows)
    {
        using var excelEngine = new ExcelEngine();

        var app = excelEngine.Excel;
        app.DefaultVersion = ExcelVersion.Xlsx;

        var workbook = app.Workbooks.Create(1);
        var sheet = workbook.Worksheets[0];
        sheet.Name = "Budget Breakdown";

        sheet.Range["A1:K1"].Merge();
        sheet.Range["A1"].Text = "PROJECT BUDGET BREAKDOWN";
        sheet.Range["A1"].CellStyle.Font.Bold = true;
        sheet.Range["A1"].CellStyle.Font.Size = 15;
        sheet.Range["A1"].CellStyle.Color = Color.FromArgb(198, 239, 206);
        sheet.Range["A1"].CellStyle.HorizontalAlignment = ExcelHAlign.HAlignCenter;

        string[] headers =
        {
        "Project",
        "Task",
        "Resource",
        "Project Budget",
        "Estimated Cost",
        "Base Task Cost",
        "Additional Cost",
        "Resource Cost",
        "Total Actual",
        "Variance",
        "Status"
    };

        for (var i = 0; i < headers.Length; i++)
        {
            var cell = sheet.Range[3, i + 1];
            cell.Text = headers[i];
            cell.CellStyle.Font.Bold = true;
            cell.CellStyle.Color = Color.FromArgb(169, 208, 142);
            cell.CellStyle.Borders[ExcelBordersIndex.EdgeBottom].LineStyle = ExcelLineStyle.Thin;
        }

        var rowIndex = 4;

        foreach (var row in rows)
        {
            sheet.Range[rowIndex, 1].Text = row.ProjectName;
            sheet.Range[rowIndex, 2].Text = row.TaskName;
            sheet.Range[rowIndex, 3].Text = row.ResourceName;
            sheet.Range[rowIndex, 4].Number = Convert.ToDouble(row.ProjectBudget);
            sheet.Range[rowIndex, 5].Number = Convert.ToDouble(row.EstimatedTaskCost);
            sheet.Range[rowIndex, 6].Number = Convert.ToDouble(row.BaseTaskCost);
            sheet.Range[rowIndex, 7].Number = Convert.ToDouble(row.AdditionalCost);
            sheet.Range[rowIndex, 8].Number = Convert.ToDouble(row.ResourceAllocationCost);
            sheet.Range[rowIndex, 9].Number = Convert.ToDouble(row.TotalActualCost);
            sheet.Range[rowIndex, 10].Number = Convert.ToDouble(row.Variance);
            sheet.Range[rowIndex, 11].Text = row.Status;

            if (row.Variance < 0)
                sheet.Range[rowIndex, 10].CellStyle.Font.Color = ExcelKnownColors.Red;

            rowIndex++;
        }

        sheet.UsedRange.AutofitColumns();

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);

        return stream.ToArray();
    }
    private async Task<List<ProjectDashboardChartPoint>> LoadUpcomingTasksAsync(string? projectCode,CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                COALESCE(NULLIF(TRIM(name), ''), CONCAT('Task ', id)) AS Label,
                DATEDIFF(COALESCE(enddate, baselineenddate), CURDATE()) AS Value,
                COALESCE(NULLIF(TRIM(status), ''), 'Unspecified') AS SecondaryLabel
            FROM tasks
            WHERE (@ProjectCode IS NULL OR projectid = @ProjectCode)
              AND COALESCE(enddate, baselineenddate) IS NOT NULL
              AND COALESCE(enddate, baselineenddate) >= CURDATE()
            ORDER BY COALESCE(enddate, baselineenddate)
            LIMIT 8;
            """;

        return await QueryChartPointsAsync(sql, new { ProjectCode = projectCode }, cancellationToken);
    }

    private static List<ProjectDashboardChartPoint> BuildCostSummary(ProjectSummaryRow projectSummary,TaskSummaryRow taskSummary,ResourceSummaryRow resourceSummary)
    {
        var estimatedProjectCost =
            taskSummary.TotalBaselineCost + resourceSummary.TotalResourceCost;

        var actualProjectCost =
            taskSummary.TotalActualCost + resourceSummary.TotalResourceAllocationCost;

        return new List<ProjectDashboardChartPoint>
        {
            new()
            {
                Label = "Project Budget",
                Value = DecimalToDouble(projectSummary.TotalBudget),
                SecondaryLabel = FormatCurrency(projectSummary.TotalBudget),
                Color = "#7c3aed"
            },
            new()
            {
                Label = "Estimated Project Cost",
                Value = DecimalToDouble(estimatedProjectCost),
                SecondaryLabel = FormatCurrency(estimatedProjectCost),
                Color = "#0ea5e9"
            },
            new()
            {
                Label = "Actual Project Cost",
                Value = DecimalToDouble(actualProjectCost),
                SecondaryLabel = FormatCurrency(actualProjectCost),
                Color = "#f97316"
            }
        };
    }
    private async Task<ResourceDashboardSummaryRow> LoadResourceDashboardSummaryAsync(
        IReadOnlyCollection<int> resourceIds,
        CancellationToken cancellationToken)
    {
        const string sql = """
    SELECT
        COALESCE(SUM(ProjectBudget), 0) AS ResourceBudget,
        COALESCE(SUM(EstimatedCost), 0) AS EstimatedCost,
        COALESCE(SUM(ActualTaskCost), 0) AS ActualTaskCost,
        COALESCE(SUM(TotalAllocatedUnits), 0) AS TotalAllocatedUnits,
        COALESCE(SUM(TotalWork), 0) AS TotalWork,
        COALESCE(AVG(ProgressValue), 0) AS AverageProgress,
        COUNT(DISTINCT TaskId) AS TotalTasks,
        COUNT(DISTINCT ProjectId) AS TotalProjects,
        COALESCE(SUM(IsCompleted), 0) AS CompletedTasks,
        COALESCE(SUM(IsActive), 0) AS ActiveTasks,
        COALESCE(SUM(IsDelayed), 0) AS DelayedTasks
    FROM
    (
        SELECT
            t.id AS TaskId,
            p.projectid AS ProjectId,
            COALESCE(p.projectbudget, 0) AS ProjectBudget,
            COALESCE(t.baselinecost, 0) AS EstimatedCost,
            COALESCE(t.cost, 0) + COALESCE(t.additionalcost, 0) AS ActualTaskCost,
            COALESCE(t.work, 0) AS TotalWork,
            SUM(COALESCE(a.Unit, 0)) AS TotalAllocatedUnits,
            CASE
                WHEN CAST(COALESCE(t.progress, 0) AS CHAR) REGEXP '^-?[0-9]+(\\.[0-9]+)?$'
                THEN CAST(t.progress AS DECIMAL(18,2))
                ELSE 0
            END AS ProgressValue,
            CASE WHEN LOWER(COALESCE(t.status, '')) IN ('completed', 'complete', 'closed') THEN 1 ELSE 0 END AS IsCompleted,
            CASE WHEN LOWER(COALESCE(t.status, '')) IN ('in progress', 'active', 'started') THEN 1 ELSE 0 END AS IsActive,
            CASE
                WHEN t.enddate IS NOT NULL
                 AND t.enddate < CURDATE()
                 AND LOWER(COALESCE(t.status, '')) NOT IN ('completed', 'complete', 'closed')
                THEN 1 ELSE 0
            END AS IsDelayed
        FROM assignments a
        INNER JOIN tasks t
            ON t.id = a.TaskId
        LEFT JOIN projects p
            ON p.projectid = t.projectid
        WHERE a.ResourceId IN @ResourceIds
        GROUP BY
            t.id,
            p.projectid,
            p.projectbudget,
            t.baselinecost,
            t.cost,
            t.additionalcost,
            t.work,
            t.progress,
            t.status,
            t.enddate
    ) x;
    """;

        return await _db.QueryFirstOrDefaultAsync<ResourceDashboardSummaryRow>(
            sql,
            new { ResourceIds = resourceIds },
            cancellationToken: cancellationToken)
            ?? new ResourceDashboardSummaryRow();
    }
    private async Task<List<ProjectDashboardChartPoint>> LoadResourceProjectHealthAsync(IReadOnlyCollection<int> resourceIds,CancellationToken cancellationToken)
    {
        const string sql = """
        SELECT
            Health AS Label,
            COUNT(*) AS Value
        FROM
        (
            SELECT DISTINCT
                p.projectid,
                CASE
                    WHEN p.enddate IS NOT NULL
                         AND p.enddate < CURDATE()
                         AND LOWER(COALESCE(p.status, '')) NOT IN ('completed', 'complete', 'closed')
                        THEN 'Delayed'
                    WHEN CAST(COALESCE(p.progress, 0) AS CHAR) REGEXP '^-?[0-9]+(\\.[0-9]+)?$'
                         AND CAST(p.progress AS DECIMAL(18,2)) >= 80
                        THEN 'Healthy'
                    WHEN CAST(COALESCE(p.progress, 0) AS CHAR) REGEXP '^-?[0-9]+(\\.[0-9]+)?$'
                         AND CAST(p.progress AS DECIMAL(18,2)) BETWEEN 40 AND 79.99
                        THEN 'Watching'
                    ELSE 'At Risk'
                END AS Health
            FROM assignments a
            INNER JOIN tasks t
                ON t.id = a.TaskId
            INNER JOIN projects p
                ON p.projectid = t.projectid
            WHERE a.ResourceId IN @ResourceIds
        ) x
        GROUP BY Health
        ORDER BY Value DESC, Health;
        """;

        return await QueryChartPointsAsync(sql, new { ResourceIds = resourceIds }, cancellationToken);
    }

    private async Task<List<ProjectDashboardChartPoint>> LoadResourceProjectStatusAsync(
        IReadOnlyCollection<int> resourceIds,
        CancellationToken cancellationToken)
    {
        const string sql = """
        SELECT
            COALESCE(NULLIF(TRIM(p.status), ''), 'Unspecified') AS Label,
            COUNT(DISTINCT p.projectid) AS Value
        FROM assignments a
        INNER JOIN tasks t
            ON t.id = a.TaskId
        INNER JOIN projects p
            ON p.projectid = t.projectid
        WHERE a.ResourceId IN @ResourceIds
        GROUP BY COALESCE(NULLIF(TRIM(p.status), ''), 'Unspecified')
        ORDER BY Value DESC, Label;
        """;

        return await QueryChartPointsAsync(sql, new { ResourceIds = resourceIds }, cancellationToken);
    }

    private async Task<List<ProjectDashboardChartPoint>> LoadResourceTaskStatusAsync(
        IReadOnlyCollection<int> resourceIds,
        CancellationToken cancellationToken)
    {
        const string sql = """
        SELECT
            COALESCE(NULLIF(TRIM(t.status), ''), 'Unspecified') AS Label,
            COUNT(*) AS Value
        FROM assignments a
        INNER JOIN tasks t
            ON t.id = a.TaskId
        WHERE a.ResourceId IN @ResourceIds
        GROUP BY COALESCE(NULLIF(TRIM(t.status), ''), 'Unspecified')
        ORDER BY Value DESC, Label;
        """;

        return await QueryChartPointsAsync(sql, new { ResourceIds = resourceIds }, cancellationToken);
    }

    private async Task<List<ResourceWorkloadPoint>> LoadResourceTeamWorkloadAsync(
        IReadOnlyCollection<int> resourceIds,
        CancellationToken cancellationToken)
    {
        const string sql = """
        SELECT
            COALESCE(NULLIF(TRIM(r.resourcename), ''), CONCAT('Resource ', r.resourceid)) AS ResourceName,

            ROUND(SUM(
                COALESCE(a.Unit, 0) *
                (
                    1 - (
                        CASE
                            WHEN CAST(COALESCE(t.progress, 0) AS CHAR) REGEXP '^-?[0-9]+(\\.[0-9]+)?$'
                            THEN LEAST(GREATEST(CAST(t.progress AS DECIMAL(18,2)), 0), 100) / 100
                            ELSE 0
                        END
                    )
                )
            ), 2) AS RemainingWeighted,

            ROUND(SUM(
                COALESCE(a.Unit, 0) *
                (
                    CASE
                        WHEN CAST(COALESCE(t.progress, 0) AS CHAR) REGEXP '^-?[0-9]+(\\.[0-9]+)?$'
                        THEN LEAST(GREATEST(CAST(t.progress AS DECIMAL(18,2)), 0), 100) / 100
                        ELSE 0
                    END
                )
            ), 2) AS CompletedWeighted,

            ROUND(SUM(COALESCE(a.Unit, 0)), 2) AS TotalAllocated

        FROM assignments a
        INNER JOIN resources r
            ON r.resourceid = a.ResourceId
        INNER JOIN tasks t
            ON t.id = a.TaskId
        WHERE a.ResourceId IN @ResourceIds
        GROUP BY r.resourceid, r.resourcename
        HAVING TotalAllocated > 0;
        """;

        var rows = await _db.QueryAsync<ResourceWorkloadPoint>(
            sql,
            new { ResourceIds = resourceIds },
            cancellationToken: cancellationToken);

        return rows.ToList();
    }

    private async Task<List<ProjectDashboardChartPoint>> LoadResourceCostVarianceAsync(
        IReadOnlyCollection<int> resourceIds,
        CancellationToken cancellationToken)
    {
        const string sql = """
        SELECT
            COALESCE(NULLIF(TRIM(t.name), ''), CONCAT('Task ', t.id)) AS Label,
            CASE
                WHEN COALESCE(t.baselinecost, 0) = 0 THEN 0
                ELSE ROUND((((COALESCE(t.cost, 0) + COALESCE(t.additionalcost, 0)) - COALESCE(t.baselinecost, 0)) / COALESCE(t.baselinecost, 0)) * 100, 2)
            END AS Value
        FROM assignments a
        INNER JOIN tasks t
            ON t.id = a.TaskId
        WHERE a.ResourceId IN @ResourceIds
        ORDER BY ABS(
            CASE
                WHEN COALESCE(t.baselinecost, 0) = 0 THEN 0
                ELSE (((COALESCE(t.cost, 0) + COALESCE(t.additionalcost, 0)) - COALESCE(t.baselinecost, 0)) / COALESCE(t.baselinecost, 0)) * 100
            END
        ) DESC
        LIMIT 6;
        """;

        var rows = await _db.QueryAsync<ProjectDashboardChartPoint>(
            sql,
            new { ResourceIds = resourceIds },
            cancellationToken: cancellationToken);

        return rows
            .Where(x => !string.IsNullOrWhiteSpace(x.Label))
            .Select(x =>
            {
                x.Color = x.Value >= 0
                    ? "#dc2626"
                    : "#16a34a";

                return x;
            })
            .ToList();
    }

    private async Task<List<ProjectDashboardChartPoint>> LoadResourceUpcomingTasksAsync(
        IReadOnlyCollection<int> resourceIds,
        CancellationToken cancellationToken)
    {
        const string sql = """
        SELECT
            COALESCE(NULLIF(TRIM(t.name), ''), CONCAT('Task ', t.id)) AS Label,
            DATEDIFF(COALESCE(t.enddate, t.baselineenddate), CURDATE()) AS Value,
            COALESCE(NULLIF(TRIM(t.status), ''), 'Unspecified') AS SecondaryLabel
        FROM assignments a
        INNER JOIN tasks t
            ON t.id = a.TaskId
        WHERE a.ResourceId IN @ResourceIds
          AND COALESCE(t.enddate, t.baselineenddate) IS NOT NULL
          AND COALESCE(t.enddate, t.baselineenddate) >= CURDATE()
        ORDER BY COALESCE(t.enddate, t.baselineenddate)
        LIMIT 8;
        """;

        return await QueryChartPointsAsync(sql, new { ResourceIds = resourceIds }, cancellationToken);
    }

    private static List<ProjectDashboardChartPoint> BuildResourceCostSummary(
        ResourceDashboardSummaryRow summary)
    {
        return new List<ProjectDashboardChartPoint>
    {
        new()
        {
            Label = "Resource Budget",
            Value = DecimalToDouble(summary.ResourceBudget),
            SecondaryLabel = FormatCurrency(summary.ResourceBudget),
            Color = "#7c3aed"
        },
        new()
        {
            Label = "Estimated Cost",
            Value = DecimalToDouble(summary.EstimatedCost),
            SecondaryLabel = FormatCurrency(summary.EstimatedCost),
            Color = "#0ea5e9"
        },
        new()
        {
            Label = "Actual Cost",
            Value = DecimalToDouble(summary.ActualTaskCost),
            SecondaryLabel = FormatCurrency(summary.ActualTaskCost),
            Color = "#f97316"
        }
    };
    }

    private static List<ProjectDashboardKpi> BuildResourceKpis(
        ResourceDashboardSummaryRow summary,
        ResourceScopeContext scope)
    {
        var budgetUtilization = summary.ResourceBudget <= 0
            ? 0
            : DecimalToDouble(summary.EstimatedCost / summary.ResourceBudget * 100);

        var taskCompletionRate = summary.TotalTasks <= 0
            ? 0
            : (double)summary.CompletedTasks / summary.TotalTasks * 100;

        var scopeText = scope.HasChildren
            ? $"{scope.VisibleResourceIds.Count:N0} team resource(s)"
            : "My assignments";

        return new List<ProjectDashboardKpi>
    {
        new()
        {
            Title = scope.HasChildren ? "Team Budget" : "Resource Budget",
            Value = FormatCurrency(summary.ResourceBudget),
            SubText = $"{summary.TotalProjects:N0} assigned project(s)",
            TrendText = $"{budgetUtilization:N1}% used",
            IconCss = "fa-solid fa-coins",
            ThemeClass = "kpi-purple"
        },
        new()
        {
            Title = "Estimated Cost",
            Value = FormatCurrency(summary.EstimatedCost),
            SubText = $"{summary.TotalTasks:N0} assigned task(s)",
            TrendText = $"{summary.ActualTaskCost:N2} actual",
            IconCss = "fa-solid fa-chart-line",
            ThemeClass = "kpi-orange"
        },
        new()
        {
            Title = "Work In Progress",
            Value = $"{summary.AverageProgress:N1}%",
            SubText = $"{summary.TotalWork:N1} work hours",
            TrendText = $"{summary.DelayedTasks:N0} delayed",
            IconCss = "fa-solid fa-bars-progress",
            ThemeClass = "kpi-blue"
        },
        new()
        {
            Title = "Task Completion",
            Value = $"{taskCompletionRate:N1}%",
            SubText = $"{summary.CompletedTasks:N0} completed",
            TrendText = $"{summary.ActiveTasks:N0} active",
            IconCss = "fa-solid fa-circle-check",
            ThemeClass = "kpi-green"
        },
        new()
        {
            Title = scope.HasChildren ? "Team Scope" : "My Scope",
            Value = scope.VisibleResourceIds.Count.ToString("N0"),
            SubText = scopeText,
            TrendText = $"{summary.TotalAllocatedUnits:N1} allocated units",
            IconCss = "fa-solid fa-users-gear",
            ThemeClass = "kpi-red"
        }
    };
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
    private static List<ProjectDashboardKpi> BuildKpis(ProjectSummaryRow projectSummary,TaskSummaryRow taskSummary,ResourceSummaryRow resourceSummary)
    {
        var budgetUtilization = projectSummary.TotalBudget <= 0
            ? 0
            : DecimalToDouble(taskSummary.TotalBaselineCost / projectSummary.TotalBudget * 100);

        var taskCompletionRate = taskSummary.TotalTasks <= 0
            ? 0
            : (double)taskSummary.CompletedTasks / taskSummary.TotalTasks * 100;

        return new List<ProjectDashboardKpi>
        {
            new()
            {
                Title = "Project Budget",
                Value = FormatCurrency(projectSummary.TotalBudget),
                SubText = $"{projectSummary.TotalProjects:N0} project(s)",
                TrendText = $"{projectSummary.ActiveProjects:N0} active",
                IconCss = "fa-solid fa-coins",
                ThemeClass = "kpi-purple"
            },
            new()
            {
                Title = "Estimated Cost",
                Value = FormatCurrency(taskSummary.TotalBaselineCost),
                SubText = $"{budgetUtilization:N1}% of budget",
                TrendText = $"{taskSummary.TotalTasks:N0} task(s)",
                IconCss = "fa-solid fa-chart-line",
                ThemeClass = "kpi-orange"
            },
            new()
            {
                Title = "Work In Progress",
                Value = $"{taskSummary.AverageProgress:N1}%",
                SubText = $"{taskSummary.TotalWork:N1} total work hours",
                TrendText = $"{taskSummary.DelayedTasks:N0} delayed",
                IconCss = "fa-solid fa-bars-progress",
                ThemeClass = "kpi-blue"
            },
            new()
            {
                Title = "Task Completion",
                Value = $"{taskCompletionRate:N1}%",
                SubText = $"{taskSummary.CompletedTasks:N0} completed",
                TrendText = $"{taskSummary.ActiveTasks:N0} active",
                IconCss = "fa-solid fa-circle-check",
                ThemeClass = "kpi-green"
            },
            new()
            {
                Title = "Resources",
                Value = $"{resourceSummary.TotalResources:N0}",
                SubText = $"{resourceSummary.AvailableResources:N0} available",
                TrendText = $"{resourceSummary.BookedResources:N0} booked",
                IconCss = "fa-solid fa-users-gear",
                ThemeClass = "kpi-red"
            }
        };
    }

    //private async Task<List<ProjectDashboardChartPoint>> QueryChartPointsAsync(
    //    string sql,
    //    object parameters,
    //    CancellationToken cancellationToken)
    //{
    //    var rows = await _db.QueryAsync<ProjectDashboardChartPoint>(
    //        sql,
    //        parameters,
    //        cancellationToken: cancellationToken);

    //    return rows
    //        .Where(x => !string.IsNullOrWhiteSpace(x.Label))
    //        .ToList();
    //}
    private async Task<List<ProjectDashboardChartPoint>> QueryChartPointsAsync(string sql,object parameters,CancellationToken cancellationToken)
    {
        var rows = await _db.QueryAsync<ProjectDashboardChartPoint>(
            sql,
            parameters,
            cancellationToken: cancellationToken);

        return rows
            .Where(x => !string.IsNullOrWhiteSpace(x.Label))
            .Select(x =>
            {
                x.Color = ResolveDashboardColor(x.Label);
                return x;
            })
            .ToList();
    }
    private static string? NormalizeProjectCode(string? projectCode)
    {
        return string.IsNullOrWhiteSpace(projectCode)
            ? null
            : projectCode.Trim();
    }

    private static string FormatCurrency(decimal value)
    {
        return value.ToString("C2", CultureInfo.CurrentCulture);
    }

    private static double DecimalToDouble(decimal value)
    {
        return Convert.ToDouble(value, CultureInfo.InvariantCulture);
    }

    private sealed class ProjectSummaryRow
    {
        public int TotalProjects { get; set; }
        public decimal TotalBudget { get; set; }
        public double AverageProgress { get; set; }
        public int ActiveProjects { get; set; }
        public int InactiveProjects { get; set; }
        public int CompletedProjects { get; set; }
    }

    private sealed class TaskSummaryRow
    {
        public int TotalTasks { get; set; }
        public decimal TotalBaselineCost { get; set; }
        public decimal TotalActualCost { get; set; }
        public double TotalWork { get; set; }
        public double TotalDuration { get; set; }
        public double AverageProgress { get; set; }
        public int CompletedTasks { get; set; }
        public int ActiveTasks { get; set; }
        public int NotStartedTasks { get; set; }
        public int DelayedTasks { get; set; }
    }

    private sealed class ResourceSummaryRow
    {
        public int TotalResources { get; set; }
        public int AvailableResources { get; set; }
        public int BookedResources { get; set; }
        public int ActiveResources { get; set; }
        public decimal TotalResourceCost { get; set; }
        public decimal TotalResourceAllocationCost { get; set; }
    }
    private sealed class ResourceDashboardSummaryRow
    {
        public decimal ResourceBudget { get; set; }
        public decimal EstimatedCost { get; set; }
        public decimal ActualTaskCost { get; set; }
        public double TotalAllocatedUnits { get; set; }
        public double TotalWork { get; set; }
        public double AverageProgress { get; set; }
        public int TotalTasks { get; set; }
        public int TotalProjects { get; set; }
        public int CompletedTasks { get; set; }
        public int ActiveTasks { get; set; }
        public int DelayedTasks { get; set; }
    }
}