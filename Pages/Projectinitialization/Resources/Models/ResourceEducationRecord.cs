namespace SmartHouse.Pages.Projectinitialization.Resources.Models
{
    public class ResourceEducationRecord
    {
        public string EducationLevelCode { get; set; } = string.Empty;
        public string EducationLevelName { get; set; } = string.Empty;
        public string Major { get; set; } = string.Empty;
        public string Institution { get; set; } = string.Empty;
        public DateTime? DateFrom { get; set; }
        public DateTime? DateTo { get; set; }

        public string? DocumentName { get; set; }
        public string? DocumentContentType { get; set; }
        public byte[]? DocumentContent { get; set; }
    }
}
