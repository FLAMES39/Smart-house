using Dapper;
using SmartHouse.Modules.Execution.Intelligence.Interfaces;
using SmartHouse.Modules.Execution.Intelligence.Models;
using SmartHouse.Modules.Execution.Intelligence.Services;
using SmartHouse.Modules.Security.Database.Transactions;
using System.Text.Json;

namespace SmartHouse.Modules.Execution.Intelligence.Repositories;

public sealed class ExecutionIntelligenceGovernanceRepository
    : IExecutionModelRegistryRepository,
      IForecastOutcomeRepository,
      IExecutionModelMetricRepository,
      IRecommendationGovernanceRepository,
      IExecutionIntelligenceRunLeaseRepository,
      IExecutionIntelligenceOperationalRepository
{
    private static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web);

    private readonly IDatabaseTransactionRunner _transactions;

    public ExecutionIntelligenceGovernanceRepository(
        IDatabaseTransactionRunner transactions)
    {
        _transactions = transactions
            ?? throw new ArgumentNullException(nameof(transactions));
    }

    public Task<ExecutionRiskModelDefinition?> GetActiveAsync(
        string databaseCode,
        string modelCode,
        CancellationToken cancellationToken = default)
    {
        ValidateDatabaseAndModelCode(databaseCode, modelCode);

        return _transactions.ExecuteAsync(
            async (connection, transaction, token) =>
            {
                const string sql = """
                    SELECT
                        modelversionid AS ModelVersionId,
                        modelcode AS ModelCode,
                        version AS Version,
                        modelstatus AS Status,
                        featureschemaversion AS FeatureSchemaVersion,
                        algorithm AS Algorithm,
                        weightsjson AS WeightsJson,
                        moderatethreshold AS ModerateThreshold,
                        highthreshold AS HighThreshold,
                        criticalthreshold AS CriticalThreshold,
                        effectivefromutc AS EffectiveFromUtc,
                        effectivetoutc AS EffectiveToUtc,
                        checksum AS Checksum,
                        createdatutc AS CreatedAtUtc,
                        approvedatutc AS ApprovedAtUtc,
                        rowversion AS RowVersion
                    FROM executionintelligencemodelversion
                    WHERE modelcode = @ModelCode
                      AND modelstatus = 'Active'
                      AND effectivefromutc <= UTC_TIMESTAMP(6)
                      AND
                      (
                          effectivetoutc IS NULL
                          OR effectivetoutc > UTC_TIMESTAMP(6)
                      )
                    ORDER BY
                        approvedatutc DESC,
                        createdatutc DESC
                    LIMIT 1;
                    """;

                var row = await connection.QuerySingleOrDefaultAsync<ModelRow>(
                    new CommandDefinition(
                        sql,
                        new { ModelCode = modelCode.Trim() },
                        transaction,
                        cancellationToken: token));

                return row?.ToModel();
            },
            connectionName: databaseCode.Trim(),
            cancellationToken: cancellationToken);
    }

    public Task<ExecutionRiskModelDefinition?> GetByIdAsync(
        string databaseCode,
        Guid modelVersionId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseCode);

        if (modelVersionId == Guid.Empty)
            throw new ArgumentException("Model version ID is required.");

        return _transactions.ExecuteAsync(
            async (connection, transaction, token) =>
            {
                const string sql = """
                    SELECT
                        modelversionid AS ModelVersionId,
                        modelcode AS ModelCode,
                        version AS Version,
                        modelstatus AS Status,
                        featureschemaversion AS FeatureSchemaVersion,
                        algorithm AS Algorithm,
                        weightsjson AS WeightsJson,
                        moderatethreshold AS ModerateThreshold,
                        highthreshold AS HighThreshold,
                        criticalthreshold AS CriticalThreshold,
                        effectivefromutc AS EffectiveFromUtc,
                        effectivetoutc AS EffectiveToUtc,
                        checksum AS Checksum,
                        createdatutc AS CreatedAtUtc,
                        approvedatutc AS ApprovedAtUtc,
                        rowversion AS RowVersion
                    FROM executionintelligencemodelversion
                    WHERE modelversionid = @ModelVersionId
                    LIMIT 1;
                    """;

                var row = await connection.QuerySingleOrDefaultAsync<ModelRow>(
                    new CommandDefinition(
                        sql,
                        new { ModelVersionId = modelVersionId.ToString() },
                        transaction,
                        cancellationToken: token));

                return row?.ToModel();
            },
            connectionName: databaseCode.Trim(),
            cancellationToken: cancellationToken);
    }

    public Task<bool> VersionExistsAsync(
        string databaseCode,
        string modelCode,
        string version,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(modelCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(version);

        return _transactions.ExecuteAsync(
            async (connection, transaction, token) =>
            {
                const string sql = """
                    SELECT COUNT(*)
                    FROM executionintelligencemodelversion
                    WHERE modelcode = @ModelCode
                      AND version = @Version;
                    """;

                var count = await connection.ExecuteScalarAsync<int>(
                    new CommandDefinition(
                        sql,
                        new
                        {
                            ModelCode = modelCode.Trim(),
                            Version = version.Trim()
                        },
                        transaction,
                        cancellationToken: token));

                return count > 0;
            },
            connectionName: databaseCode.Trim(),
            cancellationToken: cancellationToken);
    }

    public Task<Guid> CreateVersionAsync(
        string databaseCode,
        ExecutionRiskModelDefinition definition,
        string actorUserId,
        string justification,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseCode);
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentException.ThrowIfNullOrWhiteSpace(actorUserId);
        ArgumentException.ThrowIfNullOrWhiteSpace(justification);

        return _transactions.ExecuteAsync(
            async (connection, transaction, token) =>
            {
                var modelVersionId = definition.ModelVersionId == Guid.Empty
                    ? Guid.NewGuid()
                    : definition.ModelVersionId;

                const string insertSql = """
                    INSERT INTO executionintelligencemodelversion
                    (
                        modelversionid,
                        modelcode,
                        version,
                        modelstatus,
                        featureschemaversion,
                        algorithm,
                        weightsjson,
                        moderatethreshold,
                        highthreshold,
                        criticalthreshold,
                        effectivefromutc,
                        effectivetoutc,
                        checksum,
                        createdbyuserid,
                        createdatutc,
                        rowversion
                    )
                    VALUES
                    (
                        @ModelVersionId,
                        @ModelCode,
                        @Version,
                        'Draft',
                        @FeatureSchemaVersion,
                        @Algorithm,
                        @WeightsJson,
                        @ModerateThreshold,
                        @HighThreshold,
                        @CriticalThreshold,
                        @EffectiveFromUtc,
                        @EffectiveToUtc,
                        @Checksum,
                        @ActorUserId,
                        UTC_TIMESTAMP(6),
                        1
                    );
                    """;

                await connection.ExecuteAsync(
                    new CommandDefinition(
                        insertSql,
                        new
                        {
                            ModelVersionId = modelVersionId.ToString(),
                            ModelCode = definition.ModelCode.Trim(),
                            Version = definition.Version.Trim(),
                            FeatureSchemaVersion =
                                definition.FeatureSchemaVersion.Trim(),
                            Algorithm = definition.Algorithm.Trim(),
                            WeightsJson = JsonSerializer.Serialize(
                                definition.Weights,
                                JsonOptions),
                            definition.ModerateThreshold,
                            definition.HighThreshold,
                            definition.CriticalThreshold,
                            EffectiveFromUtc = EnsureUtc(
                                definition.EffectiveFromUtc),
                            EffectiveToUtc = definition.EffectiveToUtc.HasValue
                                ? EnsureUtc(definition.EffectiveToUtc.Value)
                                : (DateTime?)null,
                            definition.Checksum,
                            ActorUserId = actorUserId.Trim()
                        },
                        transaction,
                        cancellationToken: token));

                const string auditSql = """
                    INSERT INTO executionintelligencemodelaudit
                    (
                        auditid,
                        modelversionid,
                        action,
                        actoruserid,
                        comment,
                        createdatutc
                    )
                    VALUES
                    (
                        UUID(),
                        @ModelVersionId,
                        'Created',
                        @ActorUserId,
                        @Comment,
                        UTC_TIMESTAMP(6)
                    );
                    """;

                await connection.ExecuteAsync(
                    new CommandDefinition(
                        auditSql,
                        new
                        {
                            ModelVersionId = modelVersionId.ToString(),
                            ActorUserId = actorUserId.Trim(),
                            Comment = justification.Trim()
                        },
                        transaction,
                        cancellationToken: token));

                return modelVersionId;
            },
            connectionName: databaseCode.Trim(),
            cancellationToken: cancellationToken);
    }

    public Task<bool> DecideAsync(
        string databaseCode,
        ModelDecisionCommand command,
        string actorUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(actorUserId);

        if (command.ModelVersionId == Guid.Empty)
            throw new ArgumentException("Model version ID is required.");

        var isApproval = string.Equals(
            command.Decision,
            "Approve",
            StringComparison.OrdinalIgnoreCase);

        var isRejection = string.Equals(
            command.Decision,
            "Reject",
            StringComparison.OrdinalIgnoreCase);

        if (!isApproval && !isRejection)
        {
            throw new ArgumentException(
                "Model decision must be Approve or Reject.");
        }

        return _transactions.ExecuteAsync(
            async (connection, transaction, token) =>
            {
                const string selectSql = """
                    SELECT
                        modelversionid AS ModelVersionId,
                        modelcode AS ModelCode,
                        modelstatus AS Status,
                        rowversion AS RowVersion
                    FROM executionintelligencemodelversion
                    WHERE modelversionid = @ModelVersionId
                    FOR UPDATE;
                    """;

                var target = await connection
                    .QuerySingleOrDefaultAsync<ModelDecisionTargetRow>(
                        new CommandDefinition(
                            selectSql,
                            new
                            {
                                ModelVersionId =
                                    command.ModelVersionId.ToString()
                            },
                            transaction,
                            cancellationToken: token));

                if (target is null ||
                    target.RowVersion != command.ExpectedRowVersion ||
                    !IsDecisionable(target.Status))
                {
                    return false;
                }

                var targetStatus = isApproval
                    ? "Active"
                    : "Rejected";

                const string updateTargetSql = """
                    UPDATE executionintelligencemodelversion
                    SET
                        modelstatus = @TargetStatus,
                        approvedbyuserid =
                            CASE
                                WHEN @TargetStatus = 'Active'
                                THEN @ActorUserId
                                ELSE approvedbyuserid
                            END,
                        approvedatutc =
                            CASE
                                WHEN @TargetStatus = 'Active'
                                THEN UTC_TIMESTAMP(6)
                                ELSE approvedatutc
                            END,
                        rowversion = rowversion + 1
                    WHERE modelversionid = @ModelVersionId
                      AND rowversion = @ExpectedRowVersion
                      AND modelstatus IN ('Draft', 'PendingApproval');
                    """;

                var affected = await connection.ExecuteAsync(
                    new CommandDefinition(
                        updateTargetSql,
                        new
                        {
                            TargetStatus = targetStatus,
                            ActorUserId = actorUserId.Trim(),
                            ModelVersionId =
                                command.ModelVersionId.ToString(),
                            command.ExpectedRowVersion
                        },
                        transaction,
                        cancellationToken: token));

                if (affected != 1)
                    return false;

                if (isApproval)
                {
                    const string retirePreviousSql = """
                        UPDATE executionintelligencemodelversion
                        SET
                            modelstatus = 'Retired',
                            effectivetoutc = UTC_TIMESTAMP(6),
                            rowversion = rowversion + 1
                        WHERE modelcode = @ModelCode
                          AND modelversionid <> @ModelVersionId
                          AND modelstatus = 'Active';
                        """;

                    await connection.ExecuteAsync(
                        new CommandDefinition(
                            retirePreviousSql,
                            new
                            {
                                ModelCode = target.ModelCode,
                                ModelVersionId =
                                    command.ModelVersionId.ToString()
                            },
                            transaction,
                            cancellationToken: token));
                }

                const string auditSql = """
                    INSERT INTO executionintelligencemodelaudit
                    (
                        auditid,
                        modelversionid,
                        action,
                        actoruserid,
                        comment,
                        createdatutc
                    )
                    VALUES
                    (
                        UUID(),
                        @ModelVersionId,
                        @Action,
                        @ActorUserId,
                        @Comment,
                        UTC_TIMESTAMP(6)
                    );
                    """;

                await connection.ExecuteAsync(
                    new CommandDefinition(
                        auditSql,
                        new
                        {
                            ModelVersionId =
                                command.ModelVersionId.ToString(),
                            Action = isApproval ? "Approved" : "Rejected",
                            ActorUserId = actorUserId.Trim(),
                            Comment = command.Comment.Trim()
                        },
                        transaction,
                        cancellationToken: token));

                return true;
            },
            connectionName: databaseCode.Trim(),
            cancellationToken: cancellationToken);
    }

    public Task<IReadOnlyList<ExecutionRiskModelDefinition>> GetVersionsAsync(
        string databaseCode,
        string modelCode,
        CancellationToken cancellationToken = default)
    {
        ValidateDatabaseAndModelCode(databaseCode, modelCode);

        return _transactions.ExecuteAsync<IReadOnlyList<ExecutionRiskModelDefinition>>(
            async (connection, transaction, token) =>
            {
                const string sql = """
                    SELECT
                        modelversionid AS ModelVersionId,
                        modelcode AS ModelCode,
                        version AS Version,
                        modelstatus AS Status,
                        featureschemaversion AS FeatureSchemaVersion,
                        algorithm AS Algorithm,
                        weightsjson AS WeightsJson,
                        moderatethreshold AS ModerateThreshold,
                        highthreshold AS HighThreshold,
                        criticalthreshold AS CriticalThreshold,
                        effectivefromutc AS EffectiveFromUtc,
                        effectivetoutc AS EffectiveToUtc,
                        checksum AS Checksum,
                        createdatutc AS CreatedAtUtc,
                        approvedatutc AS ApprovedAtUtc,
                        rowversion AS RowVersion
                    FROM executionintelligencemodelversion
                    WHERE modelcode = @ModelCode
                    ORDER BY createdatutc DESC, version DESC;
                    """;

                var rows = await connection.QueryAsync<ModelRow>(
                    new CommandDefinition(
                        sql,
                        new { ModelCode = modelCode.Trim() },
                        transaction,
                        cancellationToken: token));

                return rows
                    .Select(row => row.ToModel())
                    .ToArray();
            },
            connectionName: databaseCode.Trim(),
            cancellationToken: cancellationToken);
    }

    public Task CaptureAsync(
       ForecastOutcomeCapture outcome,
       CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        ArgumentException.ThrowIfNullOrWhiteSpace(
            outcome.DatabaseCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(
            outcome.ProjectCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(
            outcome.TaskId);

        var normalizedDatabaseCode =
            outcome.DatabaseCode.Trim();

        var normalizedProjectCode =
            outcome.ProjectCode.Trim();

        var normalizedTaskId =
            outcome.TaskId.Trim();

        var normalizedOutcomeAtUtc =
            EnsureUtc(outcome.OutcomeAtUtc);

        var normalizedActualCompletionUtc =
            outcome.ActualCompletionUtc.HasValue
                ? EnsureUtc(outcome.ActualCompletionUtc.Value)
                : (DateTime?)null;

        return _transactions.ExecuteAsync(
            async (connection, transaction, token) =>
            {
                /*
                 * executionforecastoutcome stores one realized outcome
                 * for each forecast. forecastid is unique in the table.
                 *
                 * Prediction fields are copied from the selected task
                 * forecast. Actual-result fields come from the outcome.
                 */
                const string sql = """
                INSERT INTO executionforecastoutcome
                (
                    outcomeid,
                    forecastid,
                    databasecode,
                    projectcode,
                    taskid,
                    predictedendutc,
                    actualendutc,
                    predictedriskscore,
                    predictedprobability,
                    waslate,
                    absolutedelayerror_days,
                    recordedatutc,
                    actualcompletionutc
                )
                SELECT
                    UUID(),
                    f.forecastid,
                    @DatabaseCode,
                    @ProjectCode,
                    @TaskId,
                    f.forecastendutc,
                    @ActualCompletionUtc,
                    f.riskscore,
                    f.forecastcompletionprobability,

                    CASE
                        WHEN @ActualCompletionUtc IS NULL
                             OR f.forecastendutc IS NULL
                        THEN NULL

                        WHEN @ActualCompletionUtc >
                             f.forecastendutc
                        THEN 1

                        ELSE 0
                    END,

                    CASE
                        WHEN @ActualCompletionUtc IS NULL
                             OR f.forecastendutc IS NULL
                        THEN NULL

                        ELSE
                            ABS(
                                TIMESTAMPDIFF(
                                    SECOND,
                                    f.forecastendutc,
                                    @ActualCompletionUtc
                                )
                            ) / 86400.000000
                    END,

                    @OutcomeAtUtc,
                    @ActualCompletionUtc

                FROM executiontaskforecast f

                WHERE f.projectcode = @ProjectCode
                  AND f.taskid = @TaskId

                ORDER BY
                    CASE
                        WHEN f.forecaststatus = 'Active'
                        THEN 0
                        ELSE 1
                    END,
                    f.calculatedatutc DESC

                LIMIT 1

                ON DUPLICATE KEY UPDATE
                    databasecode =
                        VALUES(databasecode),

                    projectcode =
                        VALUES(projectcode),

                    taskid =
                        VALUES(taskid),

                    predictedendutc =
                        VALUES(predictedendutc),

                    actualendutc =
                        VALUES(actualendutc),

                    predictedriskscore =
                        VALUES(predictedriskscore),

                    predictedprobability =
                        VALUES(predictedprobability),

                    waslate =
                        VALUES(waslate),

                    absolutedelayerror_days =
                        VALUES(absolutedelayerror_days),

                    recordedatutc =
                        VALUES(recordedatutc),

                    actualcompletionutc =
                        VALUES(actualcompletionutc);
                """;

                await connection.ExecuteAsync(
                    new CommandDefinition(
                        sql,
                        new
                        {
                            DatabaseCode =
                                normalizedDatabaseCode,

                            ProjectCode =
                                normalizedProjectCode,

                            TaskId =
                                normalizedTaskId,

                            OutcomeAtUtc =
                                normalizedOutcomeAtUtc,

                            ActualCompletionUtc =
                                normalizedActualCompletionUtc
                        },
                        transaction,
                        cancellationToken: token));
            },
            connectionName: normalizedDatabaseCode,
            cancellationToken: cancellationToken);
    }
    public Task<IReadOnlyList<(
       decimal Probability,
       bool CompletedOnTime,
       int DelayErrorDays)>> GetEvaluationSamplesAsync(
       string databaseCode,
       Guid modelVersionId,
       DateTime fromUtc,
       DateTime toUtc,
       CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseCode);

        if (modelVersionId == Guid.Empty)
        {
            throw new ArgumentException(
                "Model version ID is required.",
                nameof(modelVersionId));
        }

        var normalizedDatabaseCode =
            databaseCode.Trim();

        var normalizedFromUtc =
            EnsureUtc(fromUtc);

        var normalizedToUtc =
            EnsureUtc(toUtc);

        if (normalizedToUtc < normalizedFromUtc)
        {
            throw new ArgumentException(
                "The evaluation end date cannot be before " +
                "the start date.");
        }

        return _transactions.ExecuteAsync<IReadOnlyList<(
            decimal Probability,
            bool CompletedOnTime,
            int DelayErrorDays)>>(
            async (connection, transaction, token) =>
            {
                /*
                 * executionforecastoutcome does not contain modelversionid.
                 * The model is identified through executiontaskforecast.
                 *
                 * Only completed outcome records are included in model
                 * evaluation. Incomplete outcomes must not be counted as
                 * late or as zero-delay observations.
                 */
                const string sql = """
                SELECT
                    o.predictedprobability
                        AS Probability,

                    CASE
                        WHEN o.waslate = 0
                        THEN 1
                        ELSE 0
                    END AS CompletedOnTime,

                    CAST(
                        ROUND(
                            o.absolutedelayerror_days,
                            0
                        )
                        AS SIGNED
                    ) AS DelayErrorDays

                FROM executionforecastoutcome o

                INNER JOIN executiontaskforecast f
                    ON f.forecastid = o.forecastid

                WHERE f.modelversionid = @ModelVersionId
                  AND o.databasecode = @DatabaseCode
                  AND o.recordedatutc
                      BETWEEN @FromUtc AND @ToUtc
                  AND o.waslate IS NOT NULL
                  AND o.absolutedelayerror_days IS NOT NULL

                ORDER BY
                    o.recordedatutc,
                    o.outcomeid;
                """;

                var rows =
                    await connection.QueryAsync<EvaluationSampleRow>(
                        new CommandDefinition(
                            sql,
                            new
                            {
                                ModelVersionId =
                                    modelVersionId.ToString("D"),

                                DatabaseCode =
                                    normalizedDatabaseCode,

                                FromUtc =
                                    normalizedFromUtc,

                                ToUtc =
                                    normalizedToUtc
                            },
                            transaction,
                            cancellationToken: token));

                return rows
                    .Select(row =>
                        (
                            row.Probability,
                            row.CompletedOnTime,
                            row.DelayErrorDays
                        ))
                    .ToArray();
            },
            connectionName: normalizedDatabaseCode,
            cancellationToken: cancellationToken);
    }
    public Task SaveAsync(
       string databaseCode,
       IReadOnlyCollection<ModelEvaluationMetric> metrics,
       CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseCode);
        ArgumentNullException.ThrowIfNull(metrics);

        if (metrics.Count == 0)
            return Task.CompletedTask;

        var normalizedDatabaseCode = databaseCode.Trim();

        var invalidMetric = metrics.FirstOrDefault(metric =>
            metric.ModelVersionId == Guid.Empty ||
            string.IsNullOrWhiteSpace(metric.MetricCode) ||
            metric.WindowStartUtc == default ||
            metric.WindowEndUtc == default ||
            metric.WindowEndUtc < metric.WindowStartUtc ||
            metric.SampleSize < 0);

        if (invalidMetric is not null)
        {
            throw new ArgumentException(
                "The model evaluation metrics contain an invalid model, " +
                "metric code, evaluation window or sample size.",
                nameof(metrics));
        }

        var metricGroups = metrics
            .GroupBy(metric => metric.ModelVersionId)
            .ToArray();

        return _transactions.ExecuteAsync(
            async (connection, transaction, token) =>
            {
                /*
                 * The model-metric table stores the model VERSION STRING,
                 * not the model-version GUID.
                 *
                 * Resolve each requested modelversionid to its version value.
                 */
                const string modelLookupSql = """
                SELECT
                    modelversionid AS ModelVersionId,
                    version AS ModelVersion
                FROM executionintelligencemodelversion
                WHERE modelversionid IN @ModelVersionIds;
                """;

                var requestedModelIds = metricGroups
                    .Select(group => group.Key.ToString("D"))
                    .ToArray();

                var modelVersions = (
                    await connection.QueryAsync<ModelVersionLookupRow>(
                        new CommandDefinition(
                            modelLookupSql,
                            new
                            {
                                ModelVersionIds = requestedModelIds
                            },
                            transaction,
                            cancellationToken: token)))
                    .ToDictionary(
                        row => row.ModelVersionId,
                        row => row.ModelVersion,
                        EqualityComparer<Guid>.Default);

                var missingModelIds = metricGroups
                    .Select(group => group.Key)
                    .Where(modelVersionId =>
                        !modelVersions.ContainsKey(modelVersionId))
                    .ToArray();

                if (missingModelIds.Length > 0)
                {
                    throw new InvalidOperationException(
                        "One or more model versions could not be resolved " +
                        "before saving evaluation metrics. Missing IDs: " +
                        string.Join(
                            ", ",
                            missingModelIds.Select(id => id.ToString("D"))));
                }

                /*
                 * Your existing table stores one aggregate row per
                 * evaluation run, not one row per individual metric.
                 */
                const string insertSql = """
                INSERT INTO executionintelligencemodelmetric
                (
                    metricid,
                    databasecode,
                    modelversion,
                    windowstartutc,
                    windowendutc,
                    samplecount,
                    meanabsoluteerror_days,
                    brierscore,
                    precisionhighrisk,
                    recallhighrisk,
                    calibrationerror,
                    driftstatus,
                    calculatedatutc
                )
                VALUES
                (
                    @MetricId,
                    @DatabaseCode,
                    @ModelVersion,
                    @WindowStartUtc,
                    @WindowEndUtc,
                    @SampleCount,
                    @MeanAbsoluteErrorDays,
                    @BrierScore,
                    @PrecisionHighRisk,
                    @RecallHighRisk,
                    @CalibrationError,
                    @DriftStatus,
                    UTC_TIMESTAMP(6)
                );
                """;

                var insertParameters = metricGroups
                    .Select(group =>
                    {
                        var groupMetrics = group.ToArray();

                        decimal? FindMetric(string metricCode)
                        {
                            return groupMetrics
                                .FirstOrDefault(metric =>
                                    string.Equals(
                                        metric.MetricCode,
                                        metricCode,
                                        StringComparison.OrdinalIgnoreCase))
                                ?.MetricValue;
                        }

                        return new
                        {
                            MetricId = Guid.NewGuid().ToString("D"),

                            DatabaseCode =
                                normalizedDatabaseCode,

                            ModelVersion =
                                modelVersions[group.Key],

                            WindowStartUtc =
                                EnsureUtc(
                                    groupMetrics.Min(metric =>
                                        metric.WindowStartUtc)),

                            WindowEndUtc =
                                EnsureUtc(
                                    groupMetrics.Max(metric =>
                                        metric.WindowEndUtc)),

                            SampleCount =
                                groupMetrics.Max(metric =>
                                    metric.SampleSize),

                            MeanAbsoluteErrorDays =
                                FindMetric("MAE_DELAY_DAYS"),

                            BrierScore =
                                FindMetric("BRIER_SCORE"),

                            PrecisionHighRisk =
                                FindMetric("HIGH_RISK_PRECISION"),

                            RecallHighRisk =
                                FindMetric("HIGH_RISK_RECALL"),

                            CalibrationError =
                                FindMetric("CALIBRATION_ERROR"),

                            DriftStatus =
                                ResolveStoredMetricStatus(groupMetrics)
                        };
                    })
                    .ToArray();

                await connection.ExecuteAsync(
                    new CommandDefinition(
                        insertSql,
                        insertParameters,
                        transaction,
                        cancellationToken: token));
            },
            connectionName: normalizedDatabaseCode,
            cancellationToken: cancellationToken);
    }
    private static void AddProjectedMetric(
    ICollection<ModelEvaluationMetric> destination,
    StoredModelMetricRow storedRow,
    Guid modelVersionId,
    string metricCode,
    decimal? metricValue)
    {
        if (!metricValue.HasValue)
            return;

        var metricId = Guid.TryParse(
            storedRow.MetricId,
            out var parsedMetricId)
            ? parsedMetricId
            : Guid.NewGuid();

        destination.Add(
            new ModelEvaluationMetric
            {
                /*
                 * Several projected metrics originate from one aggregate
                 * database snapshot, so they share the stored snapshot ID.
                 */
                MetricId = metricId,
                ModelVersionId = modelVersionId,
                MetricCode = metricCode,
                MetricValue = metricValue.Value,
                SampleSize = storedRow.SampleCount,
                WindowStartUtc =
                    EnsureUtc(storedRow.WindowStartUtc),
                WindowEndUtc =
                    EnsureUtc(storedRow.WindowEndUtc),
                Status = string.IsNullOrWhiteSpace(
                    storedRow.DriftStatus)
                    ? "Unknown"
                    : storedRow.DriftStatus.Trim()
            });
    }

    private static string ResolveStoredMetricStatus(
        IReadOnlyCollection<ModelEvaluationMetric> metrics)
    {
        if (metrics.Any(metric =>
                string.Equals(
                    metric.Status,
                    "Critical",
                    StringComparison.OrdinalIgnoreCase)))
        {
            return "Critical";
        }

        if (metrics.Any(metric =>
                string.Equals(
                    metric.Status,
                    "Warning",
                    StringComparison.OrdinalIgnoreCase)))
        {
            return "Warning";
        }

        if (metrics.Any(metric =>
                string.Equals(
                    metric.Status,
                    "Healthy",
                    StringComparison.OrdinalIgnoreCase)))
        {
            return "Healthy";
        }

        var firstStatus = metrics
            .Select(metric => metric.Status)
            .FirstOrDefault(status =>
                !string.IsNullOrWhiteSpace(status));

        return string.IsNullOrWhiteSpace(firstStatus)
            ? "Unknown"
            : firstStatus.Trim();
    }

    private sealed class ModelVersionLookupRow
    {
        public Guid ModelVersionId { get; set; }

        public string ModelVersion { get; set; } =
            string.Empty;
    }

    private sealed class StoredModelMetricRow
    {
        public string MetricId { get; set; } = string.Empty;
        public string DatabaseCode { get; set; } = string.Empty;
        public string ModelVersion { get; set; } = string.Empty;
        public DateTime WindowStartUtc { get; set; }
        public DateTime WindowEndUtc { get; set; }
        public int SampleCount { get; set; }
        public decimal? MeanAbsoluteErrorDays { get; set; }
        public decimal? BrierScore { get; set; }
        public decimal? PrecisionHighRisk { get; set; }
        public decimal? RecallHighRisk { get; set; }
        public decimal? CalibrationError { get; set; }
        public string DriftStatus { get; set; } = string.Empty;
        public DateTime CalculatedAtUtc { get; set; }
    }
    public Task<IReadOnlyList<ModelEvaluationMetric>> GetLatestAsync(
        string databaseCode,
        IReadOnlyCollection<Guid> modelVersionIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseCode);
        ArgumentNullException.ThrowIfNull(modelVersionIds);

        var normalizedDatabaseCode = databaseCode.Trim();

        var requestedModelVersionIds = modelVersionIds
            .Where(modelVersionId =>
                modelVersionId != Guid.Empty)
            .Distinct()
            .ToArray();

        if (requestedModelVersionIds.Length == 0)
        {
            return Task.FromResult<IReadOnlyList<ModelEvaluationMetric>>(
                Array.Empty<ModelEvaluationMetric>());
        }

        return _transactions.ExecuteAsync<IReadOnlyList<ModelEvaluationMetric>>(
            async (connection, transaction, token) =>
            {
                /*
                 * Resolve GUID model IDs to the version strings stored
                 * by executionintelligencemodelmetric.
                 */
                const string modelLookupSql = """
                SELECT
                    modelversionid AS ModelVersionId,
                    version AS ModelVersion
                FROM executionintelligencemodelversion
                WHERE modelversionid IN @ModelVersionIds;
                """;

                var modelLookups = (
                    await connection.QueryAsync<ModelVersionLookupRow>(
                        new CommandDefinition(
                            modelLookupSql,
                            new
                            {
                                ModelVersionIds =
                                    requestedModelVersionIds
                                        .Select(id => id.ToString("D"))
                                        .ToArray()
                            },
                            transaction,
                            cancellationToken: token)))
                    .ToArray();

                if (modelLookups.Length == 0)
                {
                    return Array.Empty<ModelEvaluationMetric>();
                }

                var modelIdsByVersion = modelLookups
                    .GroupBy(
                        row => row.ModelVersion,
                        StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(
                        group => group.Key,
                        group => group
                            .Select(row => row.ModelVersionId)
                            .ToArray(),
                        StringComparer.OrdinalIgnoreCase);

                var versionValues = modelIdsByVersion
                    .Keys
                    .ToArray();

                /*
                 * Load the newest aggregate snapshot for every model version.
                 *
                 * These column names match your actual table exactly.
                 */
                const string metricsSql = """
                SELECT
                    currentmetric.metricid AS MetricId,
                    currentmetric.databasecode AS DatabaseCode,
                    currentmetric.modelversion AS ModelVersion,
                    currentmetric.windowstartutc AS WindowStartUtc,
                    currentmetric.windowendutc AS WindowEndUtc,
                    currentmetric.samplecount AS SampleCount,
                    currentmetric.meanabsoluteerror_days
                        AS MeanAbsoluteErrorDays,
                    currentmetric.brierscore AS BrierScore,
                    currentmetric.precisionhighrisk
                        AS PrecisionHighRisk,
                    currentmetric.recallhighrisk
                        AS RecallHighRisk,
                    currentmetric.calibrationerror
                        AS CalibrationError,
                    currentmetric.driftstatus AS DriftStatus,
                    currentmetric.calculatedatutc AS CalculatedAtUtc
                FROM executionintelligencemodelmetric currentmetric
                WHERE currentmetric.databasecode = @DatabaseCode
                  AND currentmetric.modelversion IN @ModelVersions
                  AND NOT EXISTS
                  (
                      SELECT 1
                      FROM executionintelligencemodelmetric newer
                      WHERE newer.databasecode =
                            currentmetric.databasecode
                        AND newer.modelversion =
                            currentmetric.modelversion
                        AND
                        (
                            newer.calculatedatutc >
                                currentmetric.calculatedatutc
                            OR
                            (
                                newer.calculatedatutc =
                                    currentmetric.calculatedatutc
                                AND newer.metricid >
                                    currentmetric.metricid
                            )
                        )
                  )
                ORDER BY
                    currentmetric.modelversion;
                """;

                var storedRows = (
                    await connection.QueryAsync<StoredModelMetricRow>(
                        new CommandDefinition(
                            metricsSql,
                            new
                            {
                                DatabaseCode =
                                    normalizedDatabaseCode,

                                ModelVersions =
                                    versionValues
                            },
                            transaction,
                            cancellationToken: token)))
                    .ToArray();

                if (storedRows.Length == 0)
                {
                    return Array.Empty<ModelEvaluationMetric>();
                }

                var result = new List<ModelEvaluationMetric>();

                foreach (var storedRow in storedRows)
                {
                    if (!modelIdsByVersion.TryGetValue(
                            storedRow.ModelVersion,
                            out var matchingModelIds))
                    {
                        continue;
                    }

                    foreach (var modelVersionId in matchingModelIds)
                    {
                        AddProjectedMetric(
                            result,
                            storedRow,
                            modelVersionId,
                            "MAE_DELAY_DAYS",
                            storedRow.MeanAbsoluteErrorDays);

                        AddProjectedMetric(
                            result,
                            storedRow,
                            modelVersionId,
                            "BRIER_SCORE",
                            storedRow.BrierScore);

                        AddProjectedMetric(
                            result,
                            storedRow,
                            modelVersionId,
                            "HIGH_RISK_PRECISION",
                            storedRow.PrecisionHighRisk);

                        AddProjectedMetric(
                            result,
                            storedRow,
                            modelVersionId,
                            "HIGH_RISK_RECALL",
                            storedRow.RecallHighRisk);

                        AddProjectedMetric(
                            result,
                            storedRow,
                            modelVersionId,
                            "CALIBRATION_ERROR",
                            storedRow.CalibrationError);
                    }
                }

                return result;
            },
            connectionName: normalizedDatabaseCode,
            cancellationToken: cancellationToken);
    }
    public Task<RecommendationDecisionResult> DecideAsync(
        RecommendationDecisionCommand command,
        string actorUserId,
        string actorDisplayName,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentException.ThrowIfNullOrWhiteSpace(command.DatabaseCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(actorUserId);

        var targetStatus = command.Decision switch
        {
            var decision when string.Equals(
                decision,
                "Accept",
                StringComparison.OrdinalIgnoreCase) => "Accepted",
            var decision when string.Equals(
                decision,
                "Dismiss",
                StringComparison.OrdinalIgnoreCase) => "Dismissed",
            _ => throw new ArgumentException(
                "Recommendation decision must be Accept or Dismiss.")
        };

        return _transactions.ExecuteAsync(
            async (connection, transaction, token) =>
            {
                const string updateSql = """
                    UPDATE executionintelligencerecommendation
                    SET
                        recommendationstatus = @TargetStatus,
                        decidedbyuserid = @ActorUserId,
                        decidedatutc = UTC_TIMESTAMP(6),
                        decisionreasoncode = @ReasonCode,
                        decisioncomment = @Comment,
                        rowversion = rowversion + 1
                    WHERE recommendationid = @RecommendationId
                      AND recommendationstatus = 'Open'
                      AND rowversion = @ExpectedRowVersion;
                    """;

                var affected = await connection.ExecuteAsync(
                    new CommandDefinition(
                        updateSql,
                        new
                        {
                            TargetStatus = targetStatus,
                            ActorUserId = actorUserId.Trim(),
                            command.ReasonCode,
                            command.Comment,
                            RecommendationId =
                                command.RecommendationId.ToString(),
                            command.ExpectedRowVersion
                        },
                        transaction,
                        cancellationToken: token));

                if (affected != 1)
                {
                    return new RecommendationDecisionResult(
                        false,
                        "ConcurrencyConflict",
                        "Recommendation is no longer open or has changed.");
                }

                const string auditSql = """
                    INSERT INTO executionintelligencerecommendationaudit
                    (
                        auditid,
                        recommendationid,
                        action,
                        actoruserid,
                        actordisplayname,
                        reasoncode,
                        comment,
                        createdatutc
                    )
                    VALUES
                    (
                        UUID(),
                        @RecommendationId,
                        @Action,
                        @ActorUserId,
                        @ActorDisplayName,
                        @ReasonCode,
                        @Comment,
                        UTC_TIMESTAMP(6)
                    );
                    """;

                await connection.ExecuteAsync(
                    new CommandDefinition(
                        auditSql,
                        new
                        {
                            RecommendationId =
                                command.RecommendationId.ToString(),
                            Action = targetStatus,
                            ActorUserId = actorUserId.Trim(),
                            ActorDisplayName = actorDisplayName?.Trim()
                                ?? string.Empty,
                            command.ReasonCode,
                            command.Comment
                        },
                        transaction,
                        cancellationToken: token));

                return new RecommendationDecisionResult(
                    true,
                    "Succeeded",
                    $"Recommendation {targetStatus.ToLowerInvariant()} " +
                    "successfully.",
                    command.ExpectedRowVersion + 1);
            },
            connectionName: command.DatabaseCode.Trim(),
            cancellationToken: cancellationToken);
    }

    public Task ExpireAsync(
        string databaseCode,
        DateTime nowUtc,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseCode);

        return _transactions.ExecuteAsync(
            async (connection, transaction, token) =>
            {
                const string sql = """
                    UPDATE executionintelligencerecommendation
                    SET
                        recommendationstatus = 'Expired',
                        rowversion = rowversion + 1
                    WHERE recommendationstatus = 'Open'
                      AND expiresatutc IS NOT NULL
                      AND expiresatutc < @NowUtc;
                    """;

                await connection.ExecuteAsync(
                    new CommandDefinition(
                        sql,
                        new { NowUtc = EnsureUtc(nowUtc) },
                        transaction,
                        cancellationToken: token));
            },
            connectionName: databaseCode.Trim(),
            cancellationToken: cancellationToken);
    }

    public Task<(bool Acquired, Guid LeaseToken)> TryAcquireAsync(
        string databaseCode,
        string scopeKey,
        TimeSpan duration,
        CancellationToken cancellationToken = default)
    {
        ValidateLease(databaseCode, scopeKey, duration);

        return _transactions.ExecuteAsync(
            async (connection, transaction, token) =>
            {
                var leaseToken = Guid.NewGuid();
                var leaseSeconds = ToLeaseSeconds(duration);

                const string upsertSql = """
                    INSERT INTO executionintelligencerunlease
                    (
                        scopekey,
                        leasetoken,
                        lockeduntilutc,
                        heartbeatatutc
                    )
                    VALUES
                    (
                        @ScopeKey,
                        @LeaseToken,
                        DATE_ADD(
                            UTC_TIMESTAMP(6),
                            INTERVAL @LeaseSeconds SECOND
                        ),
                        UTC_TIMESTAMP(6)
                    )
                    ON DUPLICATE KEY UPDATE
                        leasetoken =
                            IF(
                                lockeduntilutc < UTC_TIMESTAMP(6),
                                VALUES(leasetoken),
                                leasetoken
                            ),
                        lockeduntilutc =
                            IF(
                                lockeduntilutc < UTC_TIMESTAMP(6),
                                VALUES(lockeduntilutc),
                                lockeduntilutc
                            ),
                        heartbeatatutc =
                            IF(
                                lockeduntilutc < UTC_TIMESTAMP(6),
                                UTC_TIMESTAMP(6),
                                heartbeatatutc
                            );
                    """;

                await connection.ExecuteAsync(
                    new CommandDefinition(
                        upsertSql,
                        new
                        {
                            ScopeKey = scopeKey.Trim(),
                            LeaseToken = leaseToken.ToString(),
                            LeaseSeconds = leaseSeconds
                        },
                        transaction,
                        cancellationToken: token));

                const string ownershipSql = """
                    SELECT COUNT(*)
                    FROM executionintelligencerunlease
                    WHERE scopekey = @ScopeKey
                      AND leasetoken = @LeaseToken;
                    """;

                var owned = await connection.ExecuteScalarAsync<int>(
                    new CommandDefinition(
                        ownershipSql,
                        new
                        {
                            ScopeKey = scopeKey.Trim(),
                            LeaseToken = leaseToken.ToString()
                        },
                        transaction,
                        cancellationToken: token));

                return (owned == 1, leaseToken);
            },
            connectionName: databaseCode.Trim(),
            cancellationToken: cancellationToken);
    }

    public Task<bool> RenewAsync(
        string databaseCode,
        string scopeKey,
        Guid leaseToken,
        TimeSpan duration,
        CancellationToken cancellationToken = default)
    {
        ValidateLease(databaseCode, scopeKey, duration);

        if (leaseToken == Guid.Empty)
        {
            throw new ArgumentException(
                "Lease token is required.",
                nameof(leaseToken));
        }

        return _transactions.ExecuteAsync(
            async (connection, transaction, token) =>
            {
                const string sql = """
                    UPDATE executionintelligencerunlease
                    SET
                        lockeduntilutc = DATE_ADD(
                            UTC_TIMESTAMP(6),
                            INTERVAL @LeaseSeconds SECOND
                        ),
                        heartbeatatutc = UTC_TIMESTAMP(6)
                    WHERE scopekey = @ScopeKey
                      AND leasetoken = @LeaseToken;
                    """;

                var affected = await connection.ExecuteAsync(
                    new CommandDefinition(
                        sql,
                        new
                        {
                            ScopeKey = scopeKey.Trim(),
                            LeaseToken = leaseToken.ToString(),
                            LeaseSeconds = ToLeaseSeconds(duration)
                        },
                        transaction,
                        cancellationToken: token));

                return affected == 1;
            },
            connectionName: databaseCode.Trim(),
            cancellationToken: cancellationToken);
    }

    public Task ReleaseAsync(
        string databaseCode,
        string scopeKey,
        Guid leaseToken,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(scopeKey);

        if (leaseToken == Guid.Empty)
        {
            throw new ArgumentException(
                "Lease token is required.",
                nameof(leaseToken));
        }

        return _transactions.ExecuteAsync(
            async (connection, transaction, token) =>
            {
                const string sql = """
                    DELETE FROM executionintelligencerunlease
                    WHERE scopekey = @ScopeKey
                      AND leasetoken = @LeaseToken;
                    """;

                await connection.ExecuteAsync(
                    new CommandDefinition(
                        sql,
                        new
                        {
                            ScopeKey = scopeKey.Trim(),
                            LeaseToken = leaseToken.ToString()
                        },
                        transaction,
                        cancellationToken: token));
            },
            connectionName: databaseCode.Trim(),
            cancellationToken: cancellationToken);
    }

    public Task<int> RecoverStaleRunsAsync(
        string databaseCode,
        DateTime staleBeforeUtc,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseCode);

        return _transactions.ExecuteAsync(
            async (connection, transaction, token) =>
            {
                const string sql = """
                    UPDATE executionintelligencerun
                    SET
                        runstatus = 'Abandoned',
                        completedatutc = UTC_TIMESTAMP(6),
                        error = CONCAT(
                            COALESCE(error, ''),
                            ' Recovered as stale.'
                        )
                    WHERE runstatus = 'Running'
                      AND startedatutc < @StaleBeforeUtc;
                    """;

                return await connection.ExecuteAsync(
                    new CommandDefinition(
                        sql,
                        new
                        {
                            StaleBeforeUtc = EnsureUtc(staleBeforeUtc)
                        },
                        transaction,
                        cancellationToken: token));
            },
            connectionName: databaseCode.Trim(),
            cancellationToken: cancellationToken);
    }

    public Task<IntelligenceHealthContribution> GetHealthAsync(
        string databaseCode,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseCode);

        return _transactions.ExecuteAsync(
            async (connection, transaction, token) =>
            {
                const string sql = """
                    SELECT
                        @DatabaseCode AS DatabaseCode,
                        (
                            SELECT MAX(completedatutc)
                            FROM executionintelligencerun
                            WHERE runstatus = 'Completed'
                        ) AS LastSuccessfulRunUtc,
                        (
                            SELECT COUNT(*)
                            FROM executionintelligencerun
                            WHERE runstatus = 'Failed'
                              AND startedatutc > DATE_SUB(
                                  UTC_TIMESTAMP(6),
                                  INTERVAL 24 HOUR
                              )
                        ) AS FailedRuns24Hours,
                        (
                            SELECT COUNT(*)
                            FROM executionintelligencerun
                            WHERE runstatus = 'Running'
                              AND startedatutc < DATE_SUB(
                                  UTC_TIMESTAMP(6),
                                  INTERVAL 45 MINUTE
                              )
                        ) AS StaleRunningRuns,
                        (
                            SELECT COUNT(*)
                            FROM executiontaskforecast
                            WHERE forecaststatus = 'Active'
                              AND risklevel = 'Critical'
                        ) AS CriticalForecasts,
                        (
                            SELECT COUNT(*)
                            FROM executionintelligencerecommendation
                            WHERE recommendationstatus = 'Open'
                        ) AS OpenRecommendations,
                        COALESCE(
                            (
                                SELECT metricstatus
                                FROM executionintelligencemodelmetric
                                ORDER BY createdatutc DESC
                                LIMIT 1
                            ),
                            'Unknown'
                        ) AS DriftStatus;
                    """;

                var health = await connection
                    .QuerySingleAsync<IntelligenceHealthContribution>(
                        new CommandDefinition(
                            sql,
                            new
                            {
                                DatabaseCode = databaseCode.Trim()
                            },
                            transaction,
                            cancellationToken: token));

                return health with
                {
                    OverallStatus = DetermineHealthStatus(health)
                };
            },
            connectionName: databaseCode.Trim(),
            cancellationToken: cancellationToken);
    }

    public Task<int> PurgeAsync(
        string databaseCode,
        DateTime featureBeforeUtc,
        DateTime forecastBeforeUtc,
        DateTime runBeforeUtc,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseCode);

        return _transactions.ExecuteAsync(
            async (connection, transaction, token) =>
            {
                var affected = 0;

                affected += await connection.ExecuteAsync(
                    new CommandDefinition(
                        """
                        DELETE FROM executiontaskintelligencefeature
                        WHERE calculatedatutc < @FeatureBeforeUtc;
                        """,
                        new
                        {
                            FeatureBeforeUtc = EnsureUtc(featureBeforeUtc)
                        },
                        transaction,
                        cancellationToken: token));

                affected += await connection.ExecuteAsync(
                    new CommandDefinition(
                        """
                        DELETE FROM executiontaskforecast
                        WHERE calculatedatutc < @ForecastBeforeUtc
                          AND forecaststatus = 'Superseded';
                        """,
                        new
                        {
                            ForecastBeforeUtc = EnsureUtc(forecastBeforeUtc)
                        },
                        transaction,
                        cancellationToken: token));

                affected += await connection.ExecuteAsync(
                    new CommandDefinition(
                        """
                        DELETE FROM executionprojectforecast
                        WHERE calculatedatutc < @ForecastBeforeUtc
                          AND forecaststatus = 'Superseded';
                        """,
                        new
                        {
                            ForecastBeforeUtc = EnsureUtc(forecastBeforeUtc)
                        },
                        transaction,
                        cancellationToken: token));

                affected += await connection.ExecuteAsync(
                    new CommandDefinition(
                        """
                        DELETE FROM executionintelligencerun
                        WHERE startedatutc < @RunBeforeUtc
                          AND runstatus IN
                          (
                              'Completed',
                              'Failed',
                              'Abandoned'
                          );
                        """,
                        new { RunBeforeUtc = EnsureUtc(runBeforeUtc) },
                        transaction,
                        cancellationToken: token));

                return affected;
            },
            connectionName: databaseCode.Trim(),
            cancellationToken: cancellationToken);
    }

    private static bool IsDecisionable(
        string? status) =>
        string.Equals(
            status,
            "Draft",
            StringComparison.OrdinalIgnoreCase) ||
        string.Equals(
            status,
            "PendingApproval",
            StringComparison.OrdinalIgnoreCase);

    private static string DetermineHealthStatus(
        IntelligenceHealthContribution health)
    {
        if (health.StaleRunningRuns > 0 ||
            health.FailedRuns24Hours >= 3 ||
            string.Equals(
                health.DriftStatus,
                "Critical",
                StringComparison.OrdinalIgnoreCase))
        {
            return "Critical";
        }

        if (health.FailedRuns24Hours > 0 ||
            health.CriticalForecasts > 0 ||
            string.Equals(
                health.DriftStatus,
                "Warning",
                StringComparison.OrdinalIgnoreCase))
        {
            return "Degraded";
        }

        return "Healthy";
    }

    private static void ValidateDatabaseAndModelCode(
        string databaseCode,
        string modelCode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(modelCode);
    }

    private static void ValidateLease(
        string databaseCode,
        string scopeKey,
        TimeSpan duration)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(scopeKey);

        if (duration <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(duration));
    }

    private static int ToLeaseSeconds(
        TimeSpan duration) =>
        Math.Clamp(
            (int)Math.Ceiling(duration.TotalSeconds),
            1,
            86_400);

    private static DateTime EnsureUtc(
        DateTime value) =>
        value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
        };

    private sealed class ModelDecisionTargetRow
    {
        public Guid ModelVersionId { get; init; }
        public string ModelCode { get; init; } = string.Empty;
        public string Status { get; init; } = string.Empty;
        public long RowVersion { get; init; }
    }

    private sealed class ModelRow
    {
        public Guid ModelVersionId { get; init; }
        public string ModelCode { get; init; } = string.Empty;
        public string Version { get; init; } = string.Empty;
        public string Status { get; init; } = string.Empty;
        public string FeatureSchemaVersion { get; init; } = string.Empty;
        public string Algorithm { get; init; } = string.Empty;
        public string WeightsJson { get; init; } = "{}";
        public decimal ModerateThreshold { get; init; }
        public decimal HighThreshold { get; init; }
        public decimal CriticalThreshold { get; init; }
        public DateTime EffectiveFromUtc { get; init; }
        public DateTime? EffectiveToUtc { get; init; }
        public string Checksum { get; init; } = string.Empty;
        public DateTime CreatedAtUtc { get; init; }
        public DateTime? ApprovedAtUtc { get; init; }
        public long RowVersion { get; init; }

        public ExecutionRiskModelDefinition ToModel()
        {
            IReadOnlyDictionary<string, decimal> weights;

            try
            {
                weights = JsonSerializer.Deserialize<
                              Dictionary<string, decimal>>(
                              WeightsJson,
                              JsonOptions)
                          ?? new Dictionary<string, decimal>();
            }
            catch (JsonException ex)
            {
                throw new InvalidOperationException(
                    $"Execution intelligence model '{ModelCode}' " +
                    $"version '{Version}' contains invalid weights JSON.",
                    ex);
            }

            return new ExecutionRiskModelDefinition
            {
                ModelVersionId = ModelVersionId,
                ModelCode = ModelCode,
                Version = Version,
                Status = Status,
                FeatureSchemaVersion = FeatureSchemaVersion,
                Algorithm = Algorithm,
                Weights = weights,
                ModerateThreshold = ModerateThreshold,
                HighThreshold = HighThreshold,
                CriticalThreshold = CriticalThreshold,
                EffectiveFromUtc = EnsureUtc(EffectiveFromUtc),
                EffectiveToUtc = EffectiveToUtc.HasValue
                    ? EnsureUtc(EffectiveToUtc.Value)
                    : null,
                Checksum = Checksum,
                CreatedAtUtc = EnsureUtc(CreatedAtUtc),
                ApprovedAtUtc = ApprovedAtUtc.HasValue
                    ? EnsureUtc(ApprovedAtUtc.Value)
                    : null,
                RowVersion = RowVersion
            };
        }
    }

    private sealed class EvaluationSampleRow
    {
        public decimal Probability { get; init; }
        public bool CompletedOnTime { get; init; }
        public int DelayErrorDays { get; init; }
    }
}
