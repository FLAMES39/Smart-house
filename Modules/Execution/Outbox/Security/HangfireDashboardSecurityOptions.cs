namespace SmartHouse.Modules.Execution.Outbox.Security;

public sealed class HangfireDashboardSecurityOptions
{
    public const string SectionName ="HangfireDashboardSecurity";
    public bool Enabled { get; set; }
    public bool AllowLocalRequestsInDevelopment { get; set; } = true;
    public List<string> AllowedUserIds { get; set; } = [];
}
