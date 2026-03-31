namespace SmartHouse.Pages.Progresstracking.TaskStatus
{
    public class ResourceAssignmentViewModel
    {
        public int ResourceId { get; set; }
        public string ResourceName { get; set; }
        public string AssignmentID { get; set; }
        public string Role { get; set; }

        public double Unit { get; set; } // This comes from AssignmentModel.Unit
        public bool IsSelected { get; set; }
    }
}
