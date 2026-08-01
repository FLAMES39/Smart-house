namespace SmartHouse.Pages.Projectinitialization.Resources.Dtos
{
    public class ResourceProfileDocumentView
    {
        public string DocumentType { get; set; } = string.Empty;
        public string FileName { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string? ContentType { get; set; }
        public byte[]? Content { get; set; }
    }
}
