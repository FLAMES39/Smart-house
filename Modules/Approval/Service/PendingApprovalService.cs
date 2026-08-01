using SmartHouse.Modules.Approval.Interface;
using SmartHouse.Modules.Approval.Model;
using SmartHouse.Modules.Security.Database.Interface;

namespace SmartHouse.Modules.Approval.Service;
public sealed class PendingApprovalService : IPendingApprovalService
{
    private const string PendingApprovalTable = "pendingapproval";
    private readonly IDapperExecutor _db;
    private readonly ILogger<PendingApprovalService> _logger;

    public PendingApprovalService(
        IDapperExecutor db,
        ILogger<PendingApprovalService> logger)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task AddAsync(PendingApprovalModel approval)
    {
        ArgumentNullException.ThrowIfNull(approval);
        ValidateApproval(approval);

        const string sql = """
            INSERT INTO pendingapproval
            (
                module,
                refno,
                rolecode,
                workflowcode,
                timestamp,
                refcode,
                sendercode,
                resourceid,
                submodule
            )
            VALUES
            (
                @Module,
                @RefNo,
                @RoleCode,
                @WorkflowCode,
                UTC_TIMESTAMP(),
                @RefCode,
                @SenderCode,
                @ResourceId,
                @SubModule
            );
            """;

        await _db.ExecuteAsync(sql, new
        {
            Module = approval.Module.Trim(),
            RefNo = approval.RefNo.Trim(),
            RoleCode = approval.RoleCode.Trim(),
            WorkflowCode = approval.WorkflowCode.Trim(),
            RefCode = NormalizeOptional(approval.RefCode),
            SenderCode = NormalizeOptional(approval.SenderCode),
            approval.ResourceId,
            SubModule = NormalizeOptional(approval.SubModule)
        });

        _logger.LogInformation(
            "Pending approval added. Module: {Module}, RefNo: {RefNo}, RoleCode: {RoleCode}, WorkflowCode: {WorkflowCode}",
            approval.Module,
            approval.RefNo,
            approval.RoleCode,
            approval.WorkflowCode);
    }

    public async Task DeleteAsync(
        string refNo,
        string module,
        string? roleCode = null,
        string? subModule = null)
    {
        var normalizedRefNo = NormalizeRequired(refNo, nameof(refNo));
        var normalizedModule = NormalizeRequired(module, nameof(module));

        var sql = """
            DELETE FROM pendingapproval
            WHERE refno = @RefNo
              AND module = @Module
            """;

        if (!string.IsNullOrWhiteSpace(roleCode))
            sql += " AND rolecode = @RoleCode";

        if (!string.IsNullOrWhiteSpace(subModule))
            sql += " AND submodule = @SubModule";

        sql += ";";

        await _db.ExecuteAsync(sql, new
        {
            RefNo = normalizedRefNo,
            Module = normalizedModule,
            RoleCode = NormalizeOptional(roleCode),
            SubModule = NormalizeOptional(subModule)
        });

        _logger.LogInformation(
            "Pending approval deleted. Module: {Module}, RefNo: {RefNo}, RoleCode: {RoleCode}, SubModule: {SubModule}",
            normalizedModule,
            normalizedRefNo,
            roleCode,
            subModule);
    }

    public async Task<List<PendingApprovalModel>> GetAsync(
        string roleCode = "",
        string module = "",
        string refNo = "",
        string workflowCode = "",
        string senderCode = "",
        string subModule = "")
    {
        var conditions = new List<string>();
        var parameters = new Dictionary<string, object?>();

        if (!string.IsNullOrWhiteSpace(roleCode))
        {
            conditions.Add("rolecode = @RoleCode");
            parameters["RoleCode"] = roleCode.Trim();
        }

        if (!string.IsNullOrWhiteSpace(module))
        {
            conditions.Add("module = @Module");
            parameters["Module"] = module.Trim();
        }

        if (!string.IsNullOrWhiteSpace(refNo))
        {
            conditions.Add("refno = @RefNo");
            parameters["RefNo"] = refNo.Trim();
        }

        if (!string.IsNullOrWhiteSpace(workflowCode))
        {
            conditions.Add("workflowcode = @WorkflowCode");
            parameters["WorkflowCode"] = workflowCode.Trim();
        }

        if (!string.IsNullOrWhiteSpace(senderCode))
        {
            conditions.Add("sendercode = @SenderCode");
            parameters["SenderCode"] = senderCode.Trim();
        }

        if (!string.IsNullOrWhiteSpace(subModule))
        {
            conditions.Add("submodule = @SubModule");
            parameters["SubModule"] = subModule.Trim();
        }

        var whereClause = conditions.Count > 0
            ? "WHERE " + string.Join(" AND ", conditions)
            : string.Empty;

        var sql = $"""
            SELECT
                autonumber AS AutoNumber,
                module AS Module,
                refno AS RefNo,
                rolecode AS RoleCode,
                workflowcode AS WorkflowCode,
                timestamp AS TimeStamp,
                refcode AS RefCode,
                sendercode AS SenderCode,
                resourceid AS ResourceId,
                submodule AS SubModule
            FROM pendingapproval
            {whereClause}
            ORDER BY timestamp DESC, autonumber DESC;
            """;

        var rows = await _db.QueryAsync<PendingApprovalModel>(sql, parameters);

        return rows.ToList();
    }

    public async Task<PendingApprovalModel?> GetCurrentAsync(string refNo, string module)
    {
        var normalizedRefNo = NormalizeRequired(refNo, nameof(refNo));
        var normalizedModule = NormalizeRequired(module, nameof(module));

        const string sql = """
            SELECT
                autonumber AS AutoNumber,
                module AS Module,
                refno AS RefNo,
                rolecode AS RoleCode,
                workflowcode AS WorkflowCode,
                timestamp AS TimeStamp,
                refcode AS RefCode,
                sendercode AS SenderCode,
                resourceid AS ResourceId,
                submodule AS SubModule
            FROM pendingapproval
            WHERE refno = @RefNo
              AND module = @Module
            ORDER BY timestamp DESC, autonumber DESC
            LIMIT 1;
            """;

        return await _db.QueryFirstOrDefaultAsync<PendingApprovalModel>(
            sql,
            new
            {
                RefNo = normalizedRefNo,
                Module = normalizedModule
            });
    }

    public async Task<bool> ExistsAsync(string refNo, string module)
    {
        var normalizedRefNo = NormalizeRequired(refNo, nameof(refNo));
        var normalizedModule = NormalizeRequired(module, nameof(module));

        const string sql = """
            SELECT COUNT(1)
            FROM pendingapproval
            WHERE refno = @RefNo
              AND module = @Module;
            """;

        var count = await _db.ExecuteScalarAsync<int>(
            sql,
            new
            {
                RefNo = normalizedRefNo,
                Module = normalizedModule
            });

        return count > 0;
    }

    public async Task MoveAsync(
        string refNo,
        string module,
        string workflowCode,
        string currentRoleCode,
        string? nextRoleCode,
        string senderCode,
        int? resourceId,
        string subModule)
    {
        var normalizedRefNo = NormalizeRequired(refNo, nameof(refNo));
        var normalizedModule = NormalizeRequired(module, nameof(module));
        var normalizedWorkflowCode = NormalizeRequired(workflowCode, nameof(workflowCode));
        var normalizedCurrentRoleCode = NormalizeRequired(currentRoleCode, nameof(currentRoleCode));
        var normalizedSenderCode = NormalizeRequired(senderCode, nameof(senderCode));

        await DeleteAsync(
            normalizedRefNo,
            normalizedModule,
            normalizedCurrentRoleCode,
            subModule);

        if (string.IsNullOrWhiteSpace(nextRoleCode))
        {
            _logger.LogInformation(
                "Pending approval closed. Module: {Module}, RefNo: {RefNo}, WorkflowCode: {WorkflowCode}",
                normalizedModule,
                normalizedRefNo,
                normalizedWorkflowCode);

            return;
        }

        await AddAsync(new PendingApprovalModel
        {
            Module = normalizedModule,
            RefNo = normalizedRefNo,
            RoleCode = nextRoleCode.Trim(),
            WorkflowCode = normalizedWorkflowCode,
            SenderCode = normalizedSenderCode,
            ResourceId = resourceId,
            SubModule = subModule
        });

        _logger.LogInformation(
            "Pending approval moved. Module: {Module}, RefNo: {RefNo}, CurrentRole: {CurrentRole}, NextRole: {NextRole}",
            normalizedModule,
            normalizedRefNo,
            normalizedCurrentRoleCode,
            nextRoleCode);
    }

    private static void ValidateApproval(PendingApprovalModel approval)
    {
        NormalizeRequired(approval.Module, nameof(approval.Module));
        NormalizeRequired(approval.RefNo, nameof(approval.RefNo));
        NormalizeRequired(approval.RoleCode, nameof(approval.RoleCode));
        NormalizeRequired(approval.WorkflowCode, nameof(approval.WorkflowCode));
    }

    private static string NormalizeRequired(string value, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException($"{parameterName} is required.", parameterName);

        return value.Trim();
    }

    private static string? NormalizeOptional(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}