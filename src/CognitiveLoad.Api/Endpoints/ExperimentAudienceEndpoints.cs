using CognitiveLoad.Contracts;
using static CognitiveLoad.Api.Mapping.AccountMapping;
using CognitiveLoad.Application.Accounts;
using System.Security.Claims;
using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Domain.Sessions;
namespace CognitiveLoad.Api.Endpoints;

public static class ExperimentAudienceEndpoints
{
    public static void MapExperimentAudienceEndpoints(this WebApplication app)
    {
        var g = app.MapGroup("/api/admin/experiments/{experimentId:guid}").RequireAuthorization("Administrator");
        g.MapGet("/audience", async (Guid experimentId, IExperimentAudienceService service) => (await service.AudienceAsync(experimentId)).ToHttpResult());
        g.MapPost("/audience", async (Guid experimentId, AudienceRequest input, IExperimentAudienceService service) => (await service.AudienceAsync(experimentId, ToApplication(input))).ToHttpResult());
        g.MapGet("/participants", async (Guid experimentId, IExperimentAudienceService service) => (await service.ParticipantsAsync(experimentId)).ToHttpResult());
    }
}
