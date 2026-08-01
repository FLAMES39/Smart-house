namespace SmartHouse.Pages.Progresstracking.TaskStatus.Models
{
    public class AssignmentModel
    {
            public int ProjectCode { get; set; }
            public int Id { get; set; }
            public int TaskId { get; set; }
            public int ResourceId { get; set; }
            public double Unit { get; set; }
            public bool IsSelected { get; set; } // Checkbox status
    }
}
