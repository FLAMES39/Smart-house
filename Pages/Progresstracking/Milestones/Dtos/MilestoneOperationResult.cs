namespace SmartHouse.Pages.Progresstracking.Milestones.Dtos
{
    public class MilestoneOperationResult
    {
        public bool Success { get; set; }
        public string Message { get; set; } = string.Empty;
        public string? MilestoneCode { get; set; }
        public static MilestoneOperationResult Ok(string message, string? milestoneCode = null)
        {
            return new MilestoneOperationResult
            {
                Success = true,
                Message = message,
                MilestoneCode = milestoneCode
            };
        }

        public static MilestoneOperationResult Fail(string message)
        {
            return new MilestoneOperationResult
            {
                Success = false,
                Message = message
            };
        }
    }
}
