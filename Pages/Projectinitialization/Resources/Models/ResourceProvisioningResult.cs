namespace SmartHouse.Pages.Projectinitialization.Resources.Models
{
    public class ResourceProvisioningResult
    {
        public bool Succeeded { get; init; }
        public bool RequiresApproval { get; init; }
        public string Message { get; init; } = string.Empty;
        public string? RequestNo { get; init; }
        public int? ResourceId { get; init; }

        public static ResourceProvisioningResult Created(int resourceId, string message)
        {
            return new ResourceProvisioningResult
            {
                Succeeded = true,
                RequiresApproval = false,
                ResourceId = resourceId,
                Message = message
            };
        }

        public static ResourceProvisioningResult SubmittedForApproval(
            string requestNo,
            int resourceId,
            string message)
        {
            return new ResourceProvisioningResult
            {
                Succeeded = true,
                RequiresApproval = true,
                RequestNo = requestNo,
                ResourceId = resourceId,
                Message = message
            };
        }
    }
}
