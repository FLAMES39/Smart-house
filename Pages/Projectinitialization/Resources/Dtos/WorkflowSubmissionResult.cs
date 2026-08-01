namespace SmartHouse.Pages.Projectinitialization.Resources.Dtos
{
    public class WorkflowSubmissionResult
    {
        public bool Succeeded { get; init; }

        public string RequestNo { get; init; } = string.Empty;

        public string WorkflowCode { get; init; } = string.Empty;

        public string Message { get; init; } = string.Empty;

        public static WorkflowSubmissionResult Success(string requestNo, string workflowCode, string message)
            => new()
            {
                Succeeded = true,
                RequestNo = requestNo,
                WorkflowCode = workflowCode,
                Message = message
            };

        public static WorkflowSubmissionResult Failed(string message)
            => new()
            {
                Succeeded = false,
                Message = message
            };
    }
}
