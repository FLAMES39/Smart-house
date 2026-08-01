using SmartHouse.Modules.Execution.Intelligence.Interfaces;
using SmartHouse.Modules.Execution.Intelligence.Models;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SmartHouse.Modules.Execution.Intelligence.Services;

public sealed class ExecutionModelRegistryService : IExecutionModelRegistryService
{
    private readonly IExecutionModelRegistryRepository _repository;
    private readonly IExecutionIntelligenceAccessEvaluator _access;
    private readonly ICurrentExecutionActor _actor;

    public ExecutionModelRegistryService(IExecutionModelRegistryRepository repository, IExecutionIntelligenceAccessEvaluator access, ICurrentExecutionActor actor)
    { _repository=repository??throw new ArgumentNullException(nameof(repository)); _access=access??throw new ArgumentNullException(nameof(access)); _actor=actor??throw new ArgumentNullException(nameof(actor)); }

    public async Task<ExecutionRiskModelDefinition> GetRequiredActiveAsync(string databaseCode, CancellationToken cancellationToken=default)
        => await _repository.GetActiveAsync(databaseCode, "TASK_EXECUTION_RISK", cancellationToken)
           ?? throw new InvalidOperationException("No approved active execution intelligence model exists.");

    public async Task<Guid> CreateDraftAsync(string databaseCode, ExecutionRiskModelDefinition definition, string justification, CancellationToken cancellationToken=default)
    {
        await _access.DemandAdminAsync(databaseCode,cancellationToken); Validate(definition);
        var canonical = definition with { Status="Draft", Checksum=Checksum(definition) };
        var actor=await _actor.GetAsync(cancellationToken);
        return await _repository.CreateVersionAsync(databaseCode,canonical,actor.UserId,justification,cancellationToken);
    }

    public async Task ApproveAsync(ModelDecisionCommand command, CancellationToken cancellationToken=default)
    { await Decide(command with { Decision="Approve" },cancellationToken); }
    public async Task RejectAsync(ModelDecisionCommand command, CancellationToken cancellationToken=default)
    { await Decide(command with { Decision="Reject" },cancellationToken); }

    private async Task Decide(ModelDecisionCommand command, CancellationToken token)
    {
        await _access.DemandAdminAsync(command.DatabaseCode,token);
        if(string.IsNullOrWhiteSpace(command.Comment)) throw new ArgumentException("A model decision comment is required.");
        var actor=await _actor.GetAsync(token);
        if (!await _repository.DecideAsync(command.DatabaseCode,command,actor.UserId,token))
        {
            throw new ExecutionModelConcurrencyException(
                "The model version changed or is no longer in a decisionable state. " +
                "Reload the model list and try again.");
        }
        //if(!await _repository.DecideAsync(command.DatabaseCode,command,actor.UserId,token)) throw new InvalidOperationException("The model version changed or is not in a decisionable state.");
    }

    private static void Validate(ExecutionRiskModelDefinition d)
    {
        if(string.IsNullOrWhiteSpace(d.ModelCode)||string.IsNullOrWhiteSpace(d.Version)) throw new ArgumentException("Model code and version are required.");
        if(d.Weights.Count==0) throw new ArgumentException("At least one model weight is required.");
        var sum=d.Weights.Values.Sum(); if(sum<0.999m||sum>1.001m) throw new ArgumentException($"Model weights must total 1.0. Actual: {sum}.");
        if(!(d.ModerateThreshold<d.HighThreshold&&d.HighThreshold<d.CriticalThreshold&&d.CriticalThreshold<=100m)) throw new ArgumentException("Risk thresholds are invalid.");
    }
    private static string Checksum(ExecutionRiskModelDefinition d)
    { var json=JsonSerializer.Serialize(new{d.ModelCode,d.Version,d.FeatureSchemaVersion,d.Algorithm,d.Weights,d.ModerateThreshold,d.HighThreshold,d.CriticalThreshold}); return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json))); }
}

public interface ICurrentExecutionActor { Task<ExecutionActor> GetAsync(CancellationToken cancellationToken=default); }
public sealed record ExecutionActor(string UserId,string DisplayName,string DatabaseCode,IReadOnlyCollection<string> ProjectCodes,bool IsAdministrator);
