namespace SmartHouse.Modules.Execution.Ai.Options;

public sealed class ExecutionAiOptions
{
    public const string SectionName = "ExecutionAi";

    public bool Enabled { get; set; } = true;

    public string ProviderCode { get; set; } = "Gemini";

    // Leave blank to inherit Gemini:Model.
    public string? Model { get; set; }

    // Leave blank to inherit Gemini:Endpoint.
    public string? Endpoint { get; set; }

    public int TimeoutSeconds { get; set; } = 35;

    public int MaxOutputTokens { get; set; } = 2400;

    public double? Temperature { get; set; }

    public int AssessmentCacheMinutes { get; set; } = 15;

    public int MaximumPayloadCharacters { get; set; } = 12000;

    public int MaximumErrorCharacters { get; set; } = 6000;

    public int MaximumProviderInputCharacters { get; set; } =
        50000;

    public int PendingStaleMinutes { get; set; } = 10;

    public string PromptVersion { get; set; } =
        "execution-remediation-prompt-v1";

    public string PolicyVersion { get; set; } =
        "execution-remediation-policy-v1";
}