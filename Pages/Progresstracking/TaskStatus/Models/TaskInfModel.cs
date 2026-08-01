using System.ComponentModel.DataAnnotations;

namespace SmartHouse.Pages.Progresstracking.TaskStatus.Models
{
    public sealed class TaskInfModel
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
        public double? AdditionalCost { get; set; }
        public double Cost { get; set; }

        public string? ParentId { get; set; }
        public string? Predecessor { get; set; }
        public string Notes { get; set; } = string.Empty;
        public string? TaskType { get; set; }
        public string? Status { get; set; }
        public string? Priority { get; set; }

        public DateTime? BaselineStartDate { get; set; }
        public DateTime? BaselineEndDate { get; set; }
        public string? Details { get; set; }
        public string? OffSet { get; set; }
        public bool Critical { get; set; }
        public string? Predecessoridfinder { get; set; }

        public string OffSetDisplay =>
            string.IsNullOrWhiteSpace(OffSet)
                ? string.Empty
                : $"{OffSet} days";

        public string DisplayId =>
            Id is null or 0
                ? string.Empty
                : Id.Value.ToString();

        public int OffSetDisplayInt
        {
            get => int.TryParse(OffSet, out var value) ? value : 0;
            set => OffSet = value.ToString();
        }

        public List<PredecessorModel> Dependencies { get; set; } = new();

        public TaskInfModel Clone()
        {
            return new TaskInfModel
            {
                ProjectCode = ProjectCode,
                Id = Id,
                Name = Name,
                StartDate = StartDate,
                EndDate = EndDate,
                Work = Work,
                Duration = Duration,
                Progress = Progress,
                AdditionalCost = AdditionalCost,
                Cost = Cost,
                ParentId = ParentId,
                Predecessor = Predecessor,
                Notes = Notes,
                TaskType = TaskType,
                Status = Status,
                Priority = Priority,
                BaselineStartDate = BaselineStartDate,
                BaselineEndDate = BaselineEndDate,
                Details = Details,
                OffSet = OffSet,
                Critical = Critical,
                Predecessoridfinder = Predecessoridfinder,
                Dependencies = Dependencies
                    .Select(x => new PredecessorModel
                    {
                        TaskId = x.TaskId,
                        TypeText = x.TypeText,
                        TypeValue = x.TypeValue,
                        Offset = x.Offset
                    })
                    .ToList()
            };
        }
    }

}
