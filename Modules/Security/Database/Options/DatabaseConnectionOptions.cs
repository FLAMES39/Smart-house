
namespace SmartHouse.Modules.Security.Database.Options;

public  class DatabaseConnectionOptions
{
    public const string SectionName = "DatabaseConnections";
    public string DefaultConnection { get; set; } = string.Empty;
    public Dictionary<string, string> Connections { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}