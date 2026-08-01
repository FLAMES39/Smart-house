namespace SmartHouse.Pages.Projectinitialization.Tasks.Dtos
{
    public class TaskAccessRights
    {
        public bool CanView { get; set; }
        public bool CanCreate { get; set; }
        public bool CanUpdate { get; set; }
        public bool CanDelete { get; set; }
        public bool HasAny =>
            CanView ||
            CanCreate ||
            CanUpdate ||
            CanDelete;
    }
}
