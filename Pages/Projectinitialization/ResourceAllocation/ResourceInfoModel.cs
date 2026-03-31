namespace SmartHouse.Pages.Projectinitialization.ResourceAllocation
{
    public class ResourceInfoModel
    {
        public int Id { get; set; }
        public string? Name { get; set; }
        public double MaxUnit { get; set; }
        public string? Group { get; set; }
		public double? Progress { get; set; }

        public double? Duration { get; set; }

    }
}
