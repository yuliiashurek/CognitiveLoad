using CognitiveLoad.Application.Experiments;
using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Domain.Metrics;
using CognitiveLoad.Domain.Sessions;
using CognitiveLoad.Domain.Telemetry;
using Microsoft.EntityFrameworkCore;

namespace CognitiveLoad.Infrastructure.Persistence.Repositories;

internal sealed class ExperimentRepository(CognitiveLoadDbContext dbContext, Microsoft.AspNetCore.Http.IHttpContextAccessor context)
    : IExperimentRepository
{
    public void Add(Experiment experiment) {
        dbContext.Experiments.Add(experiment);
        var id=context.HttpContext?.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        if(Guid.TryParse(id,out var owner)) dbContext.Entry(experiment).Property<Guid?>("OwnerAccountId").CurrentValue=owner;
    }

    public async Task DeleteGraphAsync(Guid experimentId, CancellationToken cancellationToken = default)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await dbContext.Set<CognitiveLoad.Infrastructure.Security.ExperimentAudience>().Where(x=>x.ExperimentId==experimentId).ExecuteDeleteAsync(cancellationToken);
        await dbContext.Set<CognitiveLoad.Infrastructure.Security.ExperimentAssignment>().Where(x=>x.ExperimentId==experimentId).ExecuteDeleteAsync(cancellationToken);
        await dbContext.Set<CognitiveLoad.Infrastructure.Security.Invitation>().Where(x=>x.ExperimentId==experimentId).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.ExperimentId,(Guid?)null).SetProperty(x=>x.Status,"Cancelled"),cancellationToken);

        var interfaceIds = await dbContext.ExperimentInterfaces
            .Where(item => item.ExperimentId == experimentId)
            .Select(item => item.Id).ToArrayAsync(cancellationToken);
        var taskIds = await dbContext.ExperimentTasks
            .Where(item => interfaceIds.Contains(item.ExperimentInterfaceId))
            .Select(item => item.Id).ToArrayAsync(cancellationToken);
        var taskStepIds = await dbContext.ExperimentTaskSteps.Where(item => taskIds.Contains(item.ExperimentTaskId))
            .Select(item => item.Id).ToArrayAsync(cancellationToken);
        var referenceIds = await dbContext.ReferenceExecutions.Where(item => taskIds.Contains(item.ExperimentTaskId))
            .Select(item => item.Id).ToArrayAsync(cancellationToken);
        var referencePathIds = await dbContext.ReferenceStepPaths.Where(item => referenceIds.Contains(item.ReferenceExecutionId))
            .Select(item => item.Id).ToArrayAsync(cancellationToken);
        var accessLinkIds = await dbContext.ExperimentAccessLinks
            .Where(item => item.ExperimentId == experimentId)
            .Select(item => item.Id).ToArrayAsync(cancellationToken);
        var sessions = await dbContext.Sessions
            .Where(item => accessLinkIds.Contains(item.ExperimentAccessLinkId))
            .Select(item => new { item.Id, item.ParticipantId }).ToArrayAsync(cancellationToken);
        var sessionIds = sessions.Select(item => item.Id).ToArray();
        var participantIds = sessions.Select(item => item.ParticipantId).Distinct().ToArray();
        var interfaceExecutionIds = await dbContext.SessionInterfaceExecutions
            .Where(item => sessionIds.Contains(item.SessionId))
            .Select(item => item.Id).ToArrayAsync(cancellationToken);
        var taskExecutionIds = await dbContext.SessionTaskExecutions
            .Where(item => interfaceExecutionIds.Contains(item.SessionInterfaceExecutionId))
            .Select(item => item.Id).ToArrayAsync(cancellationToken);
        var streamIds = await dbContext.Set<TelemetryStream>()
            .Where(item => sessionIds.Contains(item.SessionId))
            .Select(item => item.Id).ToArrayAsync(cancellationToken);
        var metricIds = await dbContext.TaskMetricResults
            .Where(item => taskExecutionIds.Contains(item.SessionTaskExecutionId))
            .Select(item => item.Id).ToArrayAsync(cancellationToken);

        await dbContext.TaskInactivityIntervals.Where(item => metricIds.Contains(item.TaskMetricResultId)).ExecuteDeleteAsync(cancellationToken);
        await dbContext.TaskFocusIntervals.Where(item => metricIds.Contains(item.TaskMetricResultId)).ExecuteDeleteAsync(cancellationToken);
        await dbContext.GazeDwellIntervals.Where(item => metricIds.Contains(item.TaskMetricResultId)).ExecuteDeleteAsync(cancellationToken);
        await dbContext.Set<BrowserTelemetryEvent>().Where(item => streamIds.Contains(item.TelemetryStreamId)).ExecuteDeleteAsync(cancellationToken);
        await dbContext.Set<DomFeatureSnapshot>().Where(item => streamIds.Contains(item.TelemetryStreamId)).ExecuteDeleteAsync(cancellationToken);
        await dbContext.Set<GazeSample>().Where(item => streamIds.Contains(item.TelemetryStreamId)).ExecuteDeleteAsync(cancellationToken);
        await dbContext.Set<ClockProbeObservation>().Where(item => streamIds.Contains(item.TelemetryStreamId)).ExecuteDeleteAsync(cancellationToken);
        await dbContext.Set<TelemetryProducerCredential>().Where(item => streamIds.Contains(item.TelemetryStreamId)).ExecuteDeleteAsync(cancellationToken);
        await dbContext.Set<TelemetryClockEpoch>().Where(item => streamIds.Contains(item.TelemetryStreamId)).ExecuteDeleteAsync(cancellationToken);
        await dbContext.Set<TelemetryStream>().Where(item => streamIds.Contains(item.Id)).ExecuteDeleteAsync(cancellationToken);
        await dbContext.Set<CalibrationRun>().Where(item => sessionIds.Contains(item.SessionId)).ExecuteDeleteAsync(cancellationToken);
        await dbContext.Set<SessionAccessCredential>().Where(item => sessionIds.Contains(item.SessionId)).ExecuteDeleteAsync(cancellationToken);
        await dbContext.PostTaskWorkloadAssessments.Where(item => taskExecutionIds.Contains(item.SessionTaskExecutionId)).ExecuteDeleteAsync(cancellationToken);
        await dbContext.SessionTaskStepResults.Where(item => taskExecutionIds.Contains(item.SessionTaskExecutionId)).ExecuteDeleteAsync(cancellationToken);
        await dbContext.TaskMetricResults.Where(item => metricIds.Contains(item.Id)).ExecuteDeleteAsync(cancellationToken);
        await dbContext.SessionTaskExecutions.Where(item => taskExecutionIds.Contains(item.Id)).ExecuteDeleteAsync(cancellationToken);
        await dbContext.SessionInterfaceExecutions.Where(item => interfaceExecutionIds.Contains(item.Id)).ExecuteDeleteAsync(cancellationToken);
        await dbContext.Sessions.Where(item => sessionIds.Contains(item.Id)).ExecuteDeleteAsync(cancellationToken);
        await dbContext.Participants.Where(item => participantIds.Contains(item.Id)).ExecuteDeleteAsync(cancellationToken);
        await dbContext.ReferenceCheckpoints.Where(item => referencePathIds.Contains(item.ReferenceStepPathId)).ExecuteDeleteAsync(cancellationToken);
        await dbContext.ReferenceStepPaths.Where(item => referencePathIds.Contains(item.Id)).ExecuteDeleteAsync(cancellationToken);
        await dbContext.TaskStepCompletionSignatures.Where(item => taskStepIds.Contains(item.ExperimentTaskStepId)).ExecuteDeleteAsync(cancellationToken);
        await dbContext.ReferenceExecutions.Where(item => referenceIds.Contains(item.Id)).ExecuteDeleteAsync(cancellationToken);
        await dbContext.ExperimentAssignmentCounters.Where(item => item.ExperimentId == experimentId).ExecuteDeleteAsync(cancellationToken);
        await dbContext.ExperimentAccessLinks.Where(item => item.ExperimentId == experimentId).ExecuteDeleteAsync(cancellationToken);
        await dbContext.ExperimentTaskSteps.Where(item => taskStepIds.Contains(item.Id)).ExecuteDeleteAsync(cancellationToken);
        await dbContext.ExperimentTasks.Where(item => taskIds.Contains(item.Id)).ExecuteDeleteAsync(cancellationToken);
        await dbContext.ExperimentInterfaces.Where(item => interfaceIds.Contains(item.Id)).ExecuteDeleteAsync(cancellationToken);
        await dbContext.Experiments.Where(item => item.Id == experimentId).ExecuteDeleteAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
    }

    public Task<Experiment?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        ExperimentGraph().SingleOrDefaultAsync(item => item.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Experiment>> ListAsync(
        CancellationToken cancellationToken = default) =>
        await dbContext.Experiments
            .Where(item => EF.Property<Guid?>(item,"OwnerAccountId") == CurrentOwner())
            .AsNoTracking()
            .Include(item => item.Interfaces)
            .OrderByDescending(item => item.CreatedAt)
            .ToArrayAsync(cancellationToken);

    public async Task<AccessLinkGrant?> FindByTokenHashAsync(
        byte[] tokenHash,
        CancellationToken cancellationToken = default)
    {
        var link = await dbContext.ExperimentAccessLinks
            .SingleOrDefaultAsync(item => item.TokenHash == tokenHash, cancellationToken);
        if (link is null)
        {
            return null;
        }

        var experiment = await GetAsync(link.ExperimentId, cancellationToken);
        if (experiment is null)
        {
            return null;
        }

        return new AccessLinkGrant(
            experiment,
            experiment.AccessLinks.Single(item => item.Id == link.Id));
    }

    public Task<Experiment?> GetByAccessLinkIdAsync(
        Guid accessLinkId,
        CancellationToken cancellationToken = default) =>
        ExperimentGraph().SingleOrDefaultAsync(
            item => item.AccessLinks.Any(link => link.Id == accessLinkId),
            cancellationToken);

    private IQueryable<Experiment> ExperimentGraph() => dbContext.Experiments
        .AsSplitQuery()
        .Include(item => item.Interfaces)
        .ThenInclude(item => item.Tasks)
        .ThenInclude(item => item.Steps)
        .Include(item => item.AccessLinks);
    private Guid? CurrentOwner()=>Guid.TryParse(context.HttpContext?.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value,out var id)?id:null;
}
