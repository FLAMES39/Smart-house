namespace SmartHouse.Pages.Progresstracking.Milestones
{
    public class TasktstampModel
    {
        public int AutoNumber { get; set; }
        public int ProjectId { get; set; }
        public int TaskId { get; set; }
        public string Name { get; set; }
        public int? ParentId { get; set; }
        public double Progress { get; set; }
        public double ProjectProgress { get; set; }
        public string Status { get; set; }
        public double Work { get; set; }
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public int Duration { get; set; }
        public DateTime Timestamp { get; set; }
        public int? ResourceId { get; set; }
        public string? ResourceName { get; set; }
    }

}
