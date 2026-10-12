using System.Security.Claims;
namespace CognitiveLoad.Application.Accounts;
public interface IExperimentAudienceService
{
    Task<OperationResult> AudienceAsync(Guid experimentId);
    Task<OperationResult> AudienceAsync(Guid experimentId, AudienceCommand command);
    Task<OperationResult> ParticipantsAsync(Guid experimentId);
}
