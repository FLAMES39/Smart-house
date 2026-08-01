namespace SmartHouse.Modules.Execution.Models
{
    public class VerificationSubmissionSnapshot
    {
        public Guid SubmissionCommandId { get; init; }
        public decimal PreviousProgress { get; init; }
        public string SubmittedByUserId { get; init; } = string.Empty;
        public DateTime SubmittedAtUtc { get; init; }
    }
}
