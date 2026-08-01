//using SmartHouse.Modules.Execution.Intelligence.Constants;
using SmartHouse.Modules.Execution.Constants;
using SmartHouse.Modules.Execution.Intelligence.Interfaces;
using SmartHouse.Modules.Execution.Intelligence.Models;

namespace SmartHouse.Modules.Execution.Intelligence.Services;

public sealed class RecommendationGovernanceService : IRecommendationGovernanceService
{
    private readonly IRecommendationGovernanceRepository _repository; private readonly IExecutionIntelligenceAccessEvaluator _access; private readonly ICurrentExecutionActor _actor; private readonly IExecutionIntelligenceEventPublisher _events;
    public RecommendationGovernanceService(IRecommendationGovernanceRepository repository,IExecutionIntelligenceAccessEvaluator access,ICurrentExecutionActor actor,IExecutionIntelligenceEventPublisher events)
    { _repository=repository;_access=access;_actor=actor;_events=events; }

    public async Task<RecommendationDecisionResult> DecideAsync(RecommendationDecisionCommand command,CancellationToken cancellationToken=default)
    {
        ArgumentNullException.ThrowIfNull(command); if(command.CommandId==Guid.Empty||command.RecommendationId==Guid.Empty) throw new ArgumentException("Command and recommendation identifiers are required.");
        if(string.IsNullOrWhiteSpace(command.ReasonCode)||string.IsNullOrWhiteSpace(command.Comment)) throw new ArgumentException("Reason code and comment are required.");
        await _access.DemandOperateAsync(command.DatabaseCode,null,cancellationToken); var actor=await _actor.GetAsync(cancellationToken);
        var result=await _repository.DecideAsync(command,actor.UserId,actor.DisplayName,cancellationToken);
        if(result.Succeeded)
        {
            var type=command.Decision.Equals("Accept",StringComparison.OrdinalIgnoreCase)?ExecutionIntelligenceConstants.Events.RecommendationAccepted:ExecutionIntelligenceConstants.Events.RecommendationDismissed;
            await _events.PublishAsync(command.DatabaseCode,type,"Recommendation",command.RecommendationId.ToString(),new{command.RecommendationId,command.Decision,command.ReasonCode,ActorUserId=actor.UserId},command.CommandId,cancellationToken);
        }
        return result;
    }
}
