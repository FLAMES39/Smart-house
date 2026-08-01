namespace SmartHouse.Pages.Projectinitialization.Resources.Dtos
{
    public class ResourceWorkloadPoint
    {
        public string ResourceName { get; set; } = string.Empty;
        public double NotStartedWeighted { get; set; }
        public double InProgressWeighted { get; set; }
        public double CompletedWeighted { get; set; }
        public double DelayedWeighted { get; set; }
        public double RemainingWeighted { get; set; }  // ADD THIS
        public double TotalAllocated { get; set; }
    }
}
