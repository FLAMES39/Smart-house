namespace SmartHouse.Pages.Progresstracking.TaskStatus.Models
{
    public class PredecessorModel
    {
        public string? TaskId { get; set; }
        public string? TypeText { get; set; }// e.g., "4"
        public string? TypeValue { get; set; }       // e.g., "FS", "SS"
        public int Offset { get; set; }              // e.g., 0, +21, -2
    }
}
