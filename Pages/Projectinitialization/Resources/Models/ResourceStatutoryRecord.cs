namespace SmartHouse.Pages.Projectinitialization.Resources.Models
{
    public class ResourceStatutoryRecord
    {
        public string StatutoryCode { get; set; } = string.Empty;
        public string StatutoryName { get; set; } = string.Empty;
        public string ReferenceNumber { get; set; } = string.Empty;

        public string? DocumentName { get; set; }
        public string? DocumentContentType { get; set; }
        public byte[]? DocumentContent { get; set; }
    }
}
