using System.ComponentModel.DataAnnotations;

namespace SmartHouse.Pages.Progresstracking.TaskStatus
{
    public class TaskInfModel
    {
        public int? ProjectCode { get; set; }
        public int? Id { get; set; }
        public string? Name { get; set; }

        [DataType(DataType.Date)]
        [DisplayFormat(ApplyFormatInEditMode = true, DataFormatString = "{0:dd-MM-yyyy}")]
        public DateTime? StartDate { get; set; }
        [DataType(DataType.Date)]
        [DisplayFormat(ApplyFormatInEditMode = true, DataFormatString = "{0:dd-MM-yyyy}")]
        public DateTime? EndDate { get; set; }
        public double? Work { get; set; }
        public double? Duration { get; set; }
        public double Progress { get; set; }
        public double Cost { get; set; }
        public string? ParentId { get; set; }
        public string? Predecessor { get; set; }
        public string Notes { get; set; }
        public string? TaskType { get; set; }
        public DateTime? BaselineStartDate { get; set; }
        public DateTime? BaselineEndDate { get; set; }
        public string? Details { get; set; }
        public string? OffSet { get; set; }
        public bool Critical { get; set; }   // new property
        public string? Predecessoridfinder { get; set; }
        public string OffSetDisplay => string.IsNullOrEmpty(OffSet) ? string.Empty : $"{OffSet} days";
        // Computed property for display purposes
        public string DisplayId => (Id == null || Id == 0) ? string.Empty : Id.ToString();
        public int OffSetDisplayInt
        {
            get => int.TryParse(OffSet, out int value) ? value : 0;
            set => OffSet = value.ToString(); // Ensure OffSet is updated properly
        }
        public List<PredecessorModel> Dependencies { get; set; } = new();

    }
}
