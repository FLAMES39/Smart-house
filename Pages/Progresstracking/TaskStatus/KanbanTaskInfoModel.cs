using SmartHouse.Pages.Progresstracking.TaskStatus.Models;
using System.ComponentModel.DataAnnotations;

namespace SmartHouse.Pages.Progresstracking.TaskStatus
{
    public class KanbanTaskInfoModel
    {
        public int Id { get; set; }
        [Required]
        public string? Subject { get; set; } = String.Empty;
        [Required]
        public string? Status { get; set; } = String.Empty;
        [Required]
        public DateTime? StartTime { get; set; }
        [Required]
        public DateTime? EndTime { get; set; }
        [Required]
        public string? Priority { get; set; } = String.Empty;
        public List<ResourceInfoModel>? Resources { get; set; }
        public List<string>? Tags { get; set; }
        public string? ClassName { get; set; } = String.Empty;
        [Required]
        public string? Assignee { get; set; } = String.Empty;
        [Required]
        [Range(0, 100, ErrorMessage = "Progress value cannot be greater than 100")]
        public int Progress { get; set; }
        public string Predecessor { get; set; } = String.Empty;
        public string? Color { get; set; } = String.Empty;
        public int? ParentId { get; set; }
    }
}
