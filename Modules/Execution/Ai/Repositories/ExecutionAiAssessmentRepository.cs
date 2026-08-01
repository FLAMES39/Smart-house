using Dapper;
using SmartHouse.Modules.Execution.Ai.Interfaces;
using SmartHouse.Modules.Execution.Ai.Models;
using SmartHouse.Modules.Security.Database.Transactions;
using System.Text.Json;

namespace SmartHouse.Modules.Execution.Ai.Repositories;

public sealed class ExecutionAiAssessmentRepository
    : IExecutionAiAssessmentRepository
{
    private static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web);

    private readonly IDatabaseTransactionRunner _transactions;

    public ExecutionAiAssessmentRepository(
        IDatabaseTransactionRunner transactions)
    {
        _transactions = transactions ??
            throw new ArgumentNullException(nameof(transactions));
    }

    public Task<ExecutionRemediationAssessment?> GetReusableAsync(
        string databaseCode,
        Guid eventId,
        string evidenceFingerprint,
        DateTime nowUtc,
        CancellationToken cancellationToken = default)
    {
        ValidateDatabase(databaseCode);

        if (eventId == Guid.Empty)
        {
            throw new ArgumentException(
                "A valid event ID is required.",
                nameof(eventId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(
            evidenceFingerprint);

        const string sql = """
            SELECT assessmentjson
            FROM executionairemediationassessment
            WHERE eventid = @EventId
              AND evidencefingerprint = @EvidenceFingerprint
              AND validuntilutc > @NowUtc
            ORDER BY generatedatutc DESC
            LIMIT 1;
            """;

        return _transactions.ExecuteAsync(
            async (connection, transaction, token) =>
            {
                var json =
                    await connection.QuerySingleOrDefaultAsync<
                        string>(
                        new CommandDefinition(
                            sql,
                            new
                            {
                                EventId = eventId.ToString("D"),
                                EvidenceFingerprint =
                                    evidenceFingerprint.Trim(),
                                NowUtc = EnsureUtc(nowUtc)
                            },
                            transaction,
                            cancellationToken: token));

                if (string.IsNullOrWhiteSpace(json))
                    return null;

                try
                {
                    return JsonSerializer.Deserialize<
                        ExecutionRemediationAssessment>(
                        json,
                        JsonOptions);
                }
                catch (JsonException)
                {
                    return null;
                }
            },
            connectionName: databaseCode.Trim(),
            cancellationToken: cancellationToken);
    }

    public Task SaveAsync(
        string databaseCode,
        ExecutionRemediationAssessment assessment,
        ExecutionAiEvidencePackage evidence,
        ExecutionRemediationPolicyResult policy,
        string requestedByUserId,
        CancellationToken cancellationToken = default)
    {
        ValidateDatabase(databaseCode);
        ArgumentNullException.ThrowIfNull(assessment);
        ArgumentNullException.ThrowIfNull(evidence);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentException.ThrowIfNullOrWhiteSpace(
            requestedByUserId);

        const string sql = """
            INSERT INTO executionairemediationassessment
            (
                assessmentid,
                eventid,
                databasecode,
                assessmentstatus,
                assessmentsource,
                disposition,
                primarydiagnosis,
                summary,
                confidencescore,
                confidencelevel,
                confidencerationale,
                evidencefingerprint,
                evidencejson,
                policyjson,
                assessmentjson,
                providercode,
                modelcode,
                promptversion,
                policyversion,
                validationadjusted,
                requestedbyuserid,
                generatedatutc,
                validuntilutc
            )
            VALUES
            (
                @AssessmentId,
                @EventId,
                @DatabaseCode,
                @AssessmentStatus,
                @AssessmentSource,
                @Disposition,
                @PrimaryDiagnosis,
                @Summary,
                @ConfidenceScore,
                @ConfidenceLevel,
                @ConfidenceRationale,
                @EvidenceFingerprint,
                @EvidenceJson,
                @PolicyJson,
                @AssessmentJson,
                @ProviderCode,
                @ModelCode,
                @PromptVersion,
                @PolicyVersion,
                @ValidationAdjusted,
                @RequestedByUserId,
                @GeneratedAtUtc,
                @ValidUntilUtc
            )
            ON DUPLICATE KEY UPDATE
                assessmentstatus = VALUES(assessmentstatus),
                assessmentsource = VALUES(assessmentsource),
                disposition = VALUES(disposition),
                primarydiagnosis = VALUES(primarydiagnosis),
                summary = VALUES(summary),
                confidencescore = VALUES(confidencescore),
                confidencelevel = VALUES(confidencelevel),
                confidencerationale =
                    VALUES(confidencerationale),
                evidencefingerprint =
                    VALUES(evidencefingerprint),
                evidencejson = VALUES(evidencejson),
                policyjson = VALUES(policyjson),
                assessmentjson = VALUES(assessmentjson),
                providercode = VALUES(providercode),
                modelcode = VALUES(modelcode),
                promptversion = VALUES(promptversion),
                policyversion = VALUES(policyversion),
                validationadjusted =
                    VALUES(validationadjusted),
                requestedbyuserid =
                    VALUES(requestedbyuserid),
                generatedatutc = VALUES(generatedatutc),
                validuntilutc = VALUES(validuntilutc);
            """;

        return _transactions.ExecuteAsync(
            async (connection, transaction, token) =>
            {
                await connection.ExecuteAsync(
                    new CommandDefinition(
                        sql,
                        new
                        {
                            AssessmentId =
                                assessment.AssessmentId
                                    .ToString("D"),
                            EventId =
                                assessment.EventId.ToString("D"),
                            DatabaseCode = databaseCode.Trim(),
                            assessment.AssessmentStatus,
                            assessment.AssessmentSource,
                            assessment.Disposition,
                            assessment.PrimaryDiagnosis,
                            assessment.Summary,
                            assessment.ConfidenceScore,
                            assessment.ConfidenceLevel,
                            assessment.ConfidenceRationale,
                            assessment.EvidenceFingerprint,
                            EvidenceJson =
                                JsonSerializer.Serialize(
                                    evidence,
                                    JsonOptions),
                            PolicyJson =
                                JsonSerializer.Serialize(
                                    policy,
                                    JsonOptions),
                            AssessmentJson =
                                JsonSerializer.Serialize(
                                    assessment,
                                    JsonOptions),
                            assessment.ProviderCode,
                            assessment.ModelCode,
                            assessment.PromptVersion,
                            assessment.PolicyVersion,
                            ValidationAdjusted =
                                assessment
                                    .WasValidationAdjusted,
                            RequestedByUserId =
                                requestedByUserId.Trim(),
                            GeneratedAtUtc = EnsureUtc(
                                assessment.GeneratedAtUtc),
                            ValidUntilUtc = EnsureUtc(
                                assessment.ValidUntilUtc)
                        },
                        transaction,
                        cancellationToken: token));
            },
            connectionName: databaseCode.Trim(),
            cancellationToken: cancellationToken);
    }

    public Task SaveFeedbackAsync(
        string databaseCode,
        ExecutionAiFeedbackCommand command,
        CancellationToken cancellationToken = default)
    {
        ValidateDatabase(databaseCode);
        ArgumentNullException.ThrowIfNull(command);

        if (command.FeedbackId == Guid.Empty ||
            command.AssessmentId == Guid.Empty ||
            command.EventId == Guid.Empty)
        {
            throw new ArgumentException(
                "Feedback, assessment and event IDs are required.",
                nameof(command));
        }

        if (command.Rating is < 1 or > 5)
        {
            throw new ArgumentOutOfRangeException(
                nameof(command),
                "AI assessment rating must be between 1 and 5.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(
            command.ActorUserId);

        const string sql = """
            INSERT INTO executionairemediationfeedback
            (
                feedbackid,
                assessmentid,
                eventid,
                actoruserid,
                rating,
                comment,
                selectedactioncode,
                operationsucceeded,
                resolutioncode,
                createdatutc
            )
            VALUES
            (
                @FeedbackId,
                @AssessmentId,
                @EventId,
                @ActorUserId,
                @Rating,
                @Comment,
                @SelectedActionCode,
                @OperationSucceeded,
                @ResolutionCode,
                @CreatedAtUtc
            );
            """;

        return _transactions.ExecuteAsync(
            async (connection, transaction, token) =>
            {
                await connection.ExecuteAsync(
                    new CommandDefinition(
                        sql,
                        new
                        {
                            FeedbackId =
                                command.FeedbackId.ToString("D"),
                            AssessmentId =
                                command.AssessmentId.ToString("D"),
                            EventId =
                                command.EventId.ToString("D"),
                            ActorUserId =
                                command.ActorUserId.Trim(),
                            command.Rating,
                            Comment = EmptyToNull(
                                Limit(command.Comment, 2000)),
                            SelectedActionCode = EmptyToNull(
                                Limit(
                                    command.SelectedActionCode,
                                    100)),
                            command.OperationSucceeded,
                            ResolutionCode = EmptyToNull(
                                Limit(command.ResolutionCode, 100)),
                            CreatedAtUtc = EnsureUtc(
                                command.CreatedAtUtc)
                        },
                        transaction,
                        cancellationToken: token));
            },
            connectionName: databaseCode.Trim(),
            cancellationToken: cancellationToken);
    }

    private static void ValidateDatabase(string databaseCode) =>
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseCode);

    private static string? EmptyToNull(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? null
            : value.Trim();

    private static string? Limit(
        string? value,
        int maximum)
    {
        var normalized = value?.Trim();

        if (string.IsNullOrWhiteSpace(normalized))
            return null;

        return normalized.Length <= maximum
            ? normalized
            : normalized[..maximum];
    }

    private static DateTime EnsureUtc(DateTime value) =>
        value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(
                value,
                DateTimeKind.Utc)
        };
}