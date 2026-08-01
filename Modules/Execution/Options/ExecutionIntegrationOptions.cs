namespace SmartHouse.Modules.Execution.Integration.Options;

public sealed class ExecutionIntegrationOptions
{
    public const string SectionName = "ExecutionIntegration";
    public bool EnableRealtime { get; set; } = true;
    public bool EnableNotifications { get; set; } = true;
    public bool FailWhenPolicyMissing { get; set; } = true;
    public bool ValidateConfigurationOnStartup { get; set; } = true;
    public string SystemActor { get; set; } = "SYSTEM";
    public int DeliveryLeaseSeconds { get; set; } = 300;
    public int MaximumDeliveryAttempts { get; set; } = 8;
}
