namespace SmartHouse.Modules.Execution.Outbox.Interfaces;

public interface IConfiguredDatabaseCatalog
{
    IReadOnlyList<string> GetConfiguredDatabaseCodes();
    string RequireConfiguredDatabaseCode(string databaseCode);
}
