namespace SmartHouse.Pages.Projectinitialization.Resources.Dtos
{
    public class ResourceScopeContext
    {
        public bool IsAuthenticated { get; init; }
        public bool CanViewFullDashboard { get; init; }
        public int CurrentResourceId { get; init; }
        public IReadOnlyList<int> VisibleResourceIds { get; init; } = Array.Empty<int>();
        public bool HasResource => CurrentResourceId > 0;
        public bool HasChildren => VisibleResourceIds.Count > 1;
        public bool IsSelfOnly => VisibleResourceIds.Count == 1;
    }
}
