namespace SmartHouse.Pages.Projectinitialization.Resources.Models
{
    public class ResourceBenevolenceRecord
    {
        public string Type { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string Gender { get; set; } = string.Empty;
        public string Relationship { get; set; } = string.Empty;
        public DateTime? DateOfBirth { get; set; }

        public string Telephone1 { get; set; } = string.Empty;
        public string Telephone2 { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public string Nationality { get; set; } = string.Empty;
        public string PhysicalAddress { get; set; } = string.Empty;

        public string? DocumentName { get; set; }
        public string? DocumentContentType { get; set; }
        public byte[]? DocumentContent { get; set; }
    }
}
