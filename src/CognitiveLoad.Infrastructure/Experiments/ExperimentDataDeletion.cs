using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Domain.Telemetry;
using CognitiveLoad.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CognitiveLoad.Infrastructure.Experiments;

// Called inside the definition service's transaction. A removed condition does not erase other conditions.
internal sealed class ExperimentDataDeletion(CognitiveLoadDbContext db)
{
	public async Task RunsAsync(Guid[] interfaceIds, CancellationToken ct)
	{
		var executions = await db.SessionInterfaceExecutions.Where(x => interfaceIds.Contains(x.ExperimentInterfaceId))
			.Select(x => new { x.Id, x.SessionId }).ToArrayAsync(ct);
		var executionIds = executions.Select(x => x.Id).ToArray();
		var sessionIds = executions.Select(x => x.SessionId).Distinct().ToArray();
		var taskIds = await db.SessionTaskExecutions.Where(x => executionIds.Contains(x.SessionInterfaceExecutionId)).Select(x => x.Id).ToArrayAsync(ct);
		var streamIds = await db.Set<TelemetryStream>().Where(x => executionIds.Contains(x.SessionInterfaceExecutionId)).Select(x => x.Id).ToArrayAsync(ct);
		var metricIds = await db.TaskMetricResults.Where(x => taskIds.Contains(x.SessionTaskExecutionId)).Select(x => x.Id).ToArrayAsync(ct);
		await db.TaskInactivityIntervals.Where(x => metricIds.Contains(x.TaskMetricResultId)).ExecuteDeleteAsync(ct);
		await db.TaskFocusIntervals.Where(x => metricIds.Contains(x.TaskMetricResultId)).ExecuteDeleteAsync(ct);
		await db.GazeDwellIntervals.Where(x => metricIds.Contains(x.TaskMetricResultId)).ExecuteDeleteAsync(ct);
		await db.Set<BrowserTelemetryEvent>().Where(x => streamIds.Contains(x.TelemetryStreamId)).ExecuteDeleteAsync(ct);
		await db.Set<DomFeatureSnapshot>().Where(x => streamIds.Contains(x.TelemetryStreamId)).ExecuteDeleteAsync(ct);
		await db.Set<GazeSample>().Where(x => streamIds.Contains(x.TelemetryStreamId)).ExecuteDeleteAsync(ct);
		await db.Set<ClockProbeObservation>().Where(x => streamIds.Contains(x.TelemetryStreamId)).ExecuteDeleteAsync(ct);
		await db.Set<TelemetryProducerCredential>().Where(x => streamIds.Contains(x.TelemetryStreamId)).ExecuteDeleteAsync(ct);
		await db.Set<TelemetryClockEpoch>().Where(x => streamIds.Contains(x.TelemetryStreamId)).ExecuteDeleteAsync(ct);
		await db.Set<TelemetryStream>().Where(x => streamIds.Contains(x.Id)).ExecuteDeleteAsync(ct);
		await db.PostTaskWorkloadAssessments.Where(x => taskIds.Contains(x.SessionTaskExecutionId)).ExecuteDeleteAsync(ct);
		await db.SessionTaskStepResults.Where(x => taskIds.Contains(x.SessionTaskExecutionId)).ExecuteDeleteAsync(ct);
		await db.TaskMetricResults.Where(x => metricIds.Contains(x.Id)).ExecuteDeleteAsync(ct);
		await db.Set<CognitiveLoad.Infrastructure.Metrics.WorkloadPrediction>().Where(x => taskIds.Contains(x.SessionTaskExecutionId)).ExecuteDeleteAsync(ct);
		await db.SessionTaskExecutions.Where(x => taskIds.Contains(x.Id)).ExecuteDeleteAsync(ct);
		await db.SessionInterfaceExecutions.Where(x => executionIds.Contains(x.Id)).ExecuteDeleteAsync(ct);
		var emptySessions = await db.Sessions.Where(x => sessionIds.Contains(x.Id)
			&& !db.SessionInterfaceExecutions.Any(e => e.SessionId == x.Id)).Select(x => new { x.Id, x.ParticipantId }).ToArrayAsync(ct);
		var emptyIds = emptySessions.Select(x => x.Id).ToArray();
		await db.Set<CalibrationRun>().Where(x => emptyIds.Contains(x.SessionId)).ExecuteDeleteAsync(ct);
		await db.Set<SessionAccessCredential>().Where(x => emptyIds.Contains(x.SessionId)).ExecuteDeleteAsync(ct);
		await db.Sessions.Where(x => emptyIds.Contains(x.Id)).ExecuteDeleteAsync(ct);
		var participants = emptySessions.Select(x => x.ParticipantId).ToArray();
		await db.Participants.Where(x => participants.Contains(x.Id) && !db.Sessions.Any(s => s.ParticipantId == x.Id)).ExecuteDeleteAsync(ct);
	}

	public async Task ReferencesAsync(Guid[] taskIds, CancellationToken ct)
	{
		var references = db.ReferenceExecutions.Where(x => taskIds.Contains(x.ExperimentTaskId)).Select(x => x.Id);
		var paths = db.ReferenceStepPaths.Where(x => references.Contains(x.ReferenceExecutionId)).Select(x => x.Id);
		await db.ReferenceCheckpoints.Where(x => paths.Contains(x.ReferenceStepPathId)).ExecuteDeleteAsync(ct);
		await db.ReferenceStepPaths.Where(x => references.Contains(x.ReferenceExecutionId)).ExecuteDeleteAsync(ct);
		var steps = db.ExperimentTaskSteps.Where(x => taskIds.Contains(x.ExperimentTaskId)).Select(x => x.Id);
		await db.TaskStepCompletionSignatures.Where(x => steps.Contains(x.ExperimentTaskStepId)).ExecuteDeleteAsync(ct);
		await db.ReferenceExecutions.Where(x => taskIds.Contains(x.ExperimentTaskId)).ExecuteDeleteAsync(ct);
	}

	public async Task InterfacesAsync(Guid[] ids, CancellationToken ct)
	{
		var tasks = await db.ExperimentTasks.Where(x => ids.Contains(x.ExperimentInterfaceId)).Select(x => x.Id).ToArrayAsync(ct);
		await ReferencesAsync(tasks, ct);
		await db.ExperimentTaskSteps.Where(x => tasks.Contains(x.ExperimentTaskId)).ExecuteDeleteAsync(ct);
		await db.ExperimentTasks.Where(x => tasks.Contains(x.Id)).ExecuteDeleteAsync(ct);
		await db.ExperimentInterfaces.Where(x => ids.Contains(x.Id)).ExecuteDeleteAsync(ct);
	}
}
