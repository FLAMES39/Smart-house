namespace SmartHouse.Modules.Execution.Constants;

public static class CompletionVerificationReasonCodes
{
    public const string AcceptanceCriteriaNotMet = "AcceptanceCriteriaNotMet";
    public const string QualityIssue = "QualityIssue";
    public const string MissingEvidence = "MissingEvidence";
    public const string ScopeIncomplete = "ScopeIncomplete";
    public const string DefectFound = "DefectFound";
    public const string Other = "Other";

    public static readonly IReadOnlySet<string> All =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            AcceptanceCriteriaNotMet,
            QualityIssue,
            MissingEvidence,
            ScopeIncomplete,
            DefectFound,
            Other
        };
}
