using Microsoft.AspNetCore.Components;
using MudBlazor;
using SmartHouse.Pages.Projectinitialization.Projects.Interface;
using SmartHouse.Pages.Projectinitialization.Projects.Models;

namespace SmartHouse.Pages.Projectinitialization.Projects.Pages
{
    public partial class SwitchProject
    {
        [Inject] private IProjectSwitchingService ProjectSwitchingService { get; set; } = default!;
        [Inject] private IProjectContextService ProjectContextService { get; set; } = default!;
        [Inject] private ISnackbar Snackbar { get; set; } = default!;
        [Inject] private NavigationManager NavigationManager { get; set; } = default!;
        private CurrentProjectSummary _projectSummary = new();
        private bool _isLoading = true;
        private bool _isSwitching;
        private bool _canSwitchProject;
        private List<TaskStatusChartItem> _taskStatusChart = new();
        private string _searchText = string.Empty;

        private CurrentProjectContext _currentProject = new();

        private List<SwitchableProjectModel> _availableProjects = new();
        private List<SwitchableProjectModel> _filteredProjects = new();

        protected override async Task OnInitializedAsync()
        {
            await LoadPageAsync();
        }

        private async Task LoadPageAsync()
        {
            try
            {
                _isLoading = true;

                _canSwitchProject = await ProjectSwitchingService.CanCurrentUserSwitchProjectAsync();

                if (!_canSwitchProject)
                {
                    _availableProjects.Clear();
                    _filteredProjects.Clear();
                    _currentProject = new CurrentProjectContext();
                    return;
                }

                var currentProjectTask = ProjectContextService.GetCurrentProjectAsync();
                var switchableProjectsTask = ProjectSwitchingService.GetSwitchableProjectsAsync();

                await Task.WhenAll(currentProjectTask, switchableProjectsTask);

                _currentProject = currentProjectTask.Result;
                _projectSummary = await ProjectContextService.GetCurrentProjectSummaryAsync();
                _taskStatusChart = BuildTaskStatusChart();
                _availableProjects = switchableProjectsTask.Result.ToList();

                ApplySearchFilter();
            }
            catch (UnauthorizedAccessException)
            {
                Snackbar.Add("You are not authorized to switch projects.", Severity.Error);
                NavigationManager.NavigateTo("/mainscreen");
            }
            catch (Exception ex)
            {
                Snackbar.Add($"Failed to load project switching page. {ex.Message}", Severity.Error);
            }
            finally
            {
                _isLoading = false;
            }
        }
        private string GetHealthClass(string healthStatus)
        {
            return healthStatus switch
            {
                "Completed" => "switch-health-badge completed",
                "Delayed" => "switch-health-badge delayed",
                "At Risk" => "switch-health-badge risk",
                _ => "switch-health-badge ontrack"
            };
        }
        public sealed class TaskStatusChartItem
        {
            public string Status { get; set; } = string.Empty;
            public int Count { get; set; }
            public string Label => $"{Count}";
                public string DisplayLabel => $"{Status}: {Count}";

        }
        private List<TaskStatusChartItem> BuildTaskStatusChart()
        {
            var completed = _projectSummary.CompletedTasks;
            var delayed = _projectSummary.DelayedTasks;
            var remaining = _projectSummary.TotalTasks - completed - delayed;
            if (remaining < 0)
                remaining = 0;
            return new List<TaskStatusChartItem>
            {
                new() { Status = "Completed", Count = completed },
                new() { Status = "Delayed", Count = delayed },
                new() { Status = "Active / Other", Count = remaining }
            }
            .Where(x => x.Count > 0)
            .ToList();
        }
        private async Task SwitchProjectAsync(SwitchableProjectModel project)
        {
            if (project is null || string.IsNullOrWhiteSpace(project.ProjectId))
                return;

            if (IsCurrentProject(project))
                return;

            try
            {
                _isSwitching = true;

                await ProjectContextService.SetCurrentProjectAsync(project.ProjectId);

                _currentProject = await ProjectContextService.GetCurrentProjectAsync();

                Snackbar.Add(
                    project.IsAllProjects
                        ? "All Projects context activated successfully."
                        : $"{project.ProjectName} activated successfully.",
                    Severity.Success);

                NavigationManager.NavigateTo("/switchProject", forceLoad: true);
            }
            catch (Exception ex)
            {
                Snackbar.Add($"Project switch failed. {ex.Message}", Severity.Error);
            }
            finally
            {
                _isSwitching = false;
            }
        }

        private void OnSearchChanged(string value)
        {
            _searchText = value ?? string.Empty;
            ApplySearchFilter();
        }

        private void ApplySearchFilter()
        {
            if (string.IsNullOrWhiteSpace(_searchText))
            {
                _filteredProjects = _availableProjects.ToList();
                return;
            }

            var search = _searchText.Trim();

            _filteredProjects = _availableProjects
                .Where(project =>
                    project.ProjectName.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                    project.ProjectId.Contains(search, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        private bool IsCurrentProject(SwitchableProjectModel? project)
        {
            if (project is null || !_currentProject.HasProject)
                return false;

            if (project.IsAllProjects && _currentProject.IsAllProjects)
                return true;

            return string.Equals(
                project.ProjectId,
                _currentProject.ProjectId,
                StringComparison.OrdinalIgnoreCase);
        }

        private string GetCurrentProjectIcon()
        {
            return _currentProject.IsAllProjects
                ? Icons.Material.Filled.AllInclusive
                : Icons.Material.Filled.Folder;
        }

        private string GetCurrentProjectAvatarClass()
        {
            return _currentProject.IsAllProjects
                ? "switch-project-current-avatar-all"
                : "switch-project-current-avatar";
        }

        private string GetCurrentProjectChipClass()
        {
            return _currentProject.IsAllProjects
                ? "current-chip-all"
                : "current-chip-project";
        }
    }
}