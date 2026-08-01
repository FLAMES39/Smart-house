namespace SmartHouse.Modules.Execution.Security;
public sealed record ExecutionWorkspaceAccess
{
    public bool IsAuthenticated { get; init; }
    public bool HasProject { get; init; }
    public bool IsAllProjects { get; init; }
    public string? ProjectCode { get; init; }
    public bool CanView { get; init; }
    public bool CanEdit { get; init; }
    public bool CanApprove { get; init; }
    public bool CanCreate { get; init; }
    public bool CanDelete { get; init; }

    public bool CanReadWorkspace => IsAuthenticated && CanView;
    public bool CanMutateProject => CanReadWorkspace && HasProject && !IsAllProjects && CanEdit;
    public bool CanApproveProject => CanReadWorkspace && HasProject && !IsAllProjects && CanApprove;
}
