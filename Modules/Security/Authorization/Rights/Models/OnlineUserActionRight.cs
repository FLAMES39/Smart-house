namespace SmartHouse.Modules.Security.Authorization.Rights.Models
{
    public class OnlineUserActionRight
    {
        public string GroupCode { get; set; } = string.Empty;
        public string RightCode { get; set; } = string.Empty;
        public int Views { get; set; }
        public int Edits { get; set; }
        public int Creates { get; set; }
        public int Deletes { get; set; }
        public int Approves { get; set; }
        public string BatchCode { get; set; } = string.Empty;
        public string ModuleCode { get; set; } = string.Empty;
    }
}
