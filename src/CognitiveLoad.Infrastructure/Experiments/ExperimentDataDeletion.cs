using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Domain.Telemetry;
using CognitiveLoad.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CognitiveLoad.Infrastructure.Experiments;

// Викликається в транзакції сервісу налаштувань. Видалення однієї умови не видаляє решту.
internal sealed class ExperimentDataDeletion(CognitiveLoadDbContext db)
{

	#region Публічні методи

	/// <summary>
	/// Обробляє операцію «RunsAsync» для експерименту.
	/// </summary>
	public async Task RunsAsync(Guid[] interfaceIds, CancellationToken ct)
	{
		var executions = await db.SessionInterfaceExecutions.Where(x => interfaceIds.Contains(x.ExperimentInterfaceId))
			.Select(x => new { x.Id, x.SessionId }).ToArrayAsync(ct);
		var executionIdsSource = executions;
		System.ArgumentNullException.ThrowIfNull(executionIdsSource, "source");
		var executionIdsItems = new List<Guid>();
		foreach (var item in executionIdsSource)
		{
			var selectedItem = item.Id;
			executionIdsItems.Add(selectedItem);
		}

		var executionIds = executionIdsItems.ToArray();
		var sessionIds = executions.Select(x => x.SessionId).Distinct().ToArray();
		var taskIds = await db.SessionTaskExecutions.Where(x => executionIds.Contains(x.SessionInterfaceExecutionId))
			.Select(x => x.Id).ToArrayAsync(ct);
		var streamIds = await db.Set<TelemetryStream>()
			.Where(x => executionIds.Contains(x.SessionInterfaceExecutionId)).Select(x => x.Id).ToArrayAsync(ct);
		var metricIds = await db.TaskMetricResults.Where(x => taskIds.Contains(x.SessionTaskExecutionId))
			.Select(x => x.Id).ToArrayAsync(ct);
		await db.TaskInactivityIntervals.Where(x => metricIds.Contains(x.TaskMetricResultId)).ExecuteDeleteAsync(ct);
		await db.TaskFocusIntervals.Where(x => metricIds.Contains(x.TaskMetricResultId)).ExecuteDeleteAsync(ct);
		await db.GazeDwellIntervals.Where(x => metricIds.Contains(x.TaskMetricResultId)).ExecuteDeleteAsync(ct);
		await db.Set<BrowserTelemetryEvent>().Where(x => streamIds.Contains(x.TelemetryStreamId))
			.ExecuteDeleteAsync(ct);
		await db.Set<DomFeatureSnapshot>().Where(x => streamIds.Contains(x.TelemetryStreamId)).ExecuteDeleteAsync(ct);
		await db.Set<GazeSample>().Where(x => streamIds.Contains(x.TelemetryStreamId)).ExecuteDeleteAsync(ct);
		await db.Set<ClockProbeObservation>().Where(x => streamIds.Contains(x.TelemetryStreamId))
			.ExecuteDeleteAsync(ct);
		await db.Set<TelemetryProducerCredential>().Where(x => streamIds.Contains(x.TelemetryStreamId))
			.ExecuteDeleteAsync(ct);
		await db.Set<TelemetryClockEpoch>().Where(x => streamIds.Contains(x.TelemetryStreamId)).ExecuteDeleteAsync(ct);
		await db.Set<TelemetryStream>().Where(x => streamIds.Contains(x.Id)).ExecuteDeleteAsync(ct);
		await db.PostTaskWorkloadAssessments.Where(x => taskIds.Contains(x.SessionTaskExecutionId))
			.ExecuteDeleteAsync(ct);
		await db.SessionTaskStepResults.Where(x => taskIds.Contains(x.SessionTaskExecutionId)).ExecuteDeleteAsync(ct);
		await db.TaskMetricResults.Where(x => metricIds.Contains(x.Id)).ExecuteDeleteAsync(ct);
		await db.Set<CognitiveLoad.Infrastructure.Metrics.WorkloadPrediction>()
			.Where(x => taskIds.Contains(x.SessionTaskExecutionId)).ExecuteDeleteAsync(ct);
		await db.SessionTaskExecutions.Where(x => taskIds.Contains(x.Id)).ExecuteDeleteAsync(ct);
		await db.SessionInterfaceExecutions.Where(x => executionIds.Contains(x.Id)).ExecuteDeleteAsync(ct);
		var emptySessions = await db.Sessions.Where(x => sessionIds.Contains(x.Id)
			&& !db.SessionInterfaceExecutions.Any(e => e.SessionId == x.Id)).Select(x => new { x.Id,
			x.ParticipantId }).ToArrayAsync(ct);
		var emptyIdsSource = emptySessions;
		System.ArgumentNullException.ThrowIfNull(emptyIdsSource, "source");
		var emptyIdsItems = new List<Guid>();
		foreach (var item2 in emptyIdsSource)
		{
			var selectedItem2 = item2.Id;
			emptyIdsItems.Add(selectedItem2);
		}

		var emptyIds = emptyIdsItems.ToArray();
		await db.Set<CalibrationRun>().Where(x => emptyIds.Contains(x.SessionId)).ExecuteDeleteAsync(ct);
		await db.Set<SessionAccessCredential>().Where(x => emptyIds.Contains(x.SessionId)).ExecuteDeleteAsync(ct);
		await db.Sessions.Where(x => emptyIds.Contains(x.Id)).ExecuteDeleteAsync(ct);
		var participantsSource = emptySessions;
		System.ArgumentNullException.ThrowIfNull(participantsSource, "source");
		var participantsItems = new List<Guid>();
		foreach (var item3 in participantsSource)
		{
			var selectedItem3 = item3.ParticipantId;
			participantsItems.Add(selectedItem3);
		}

		var participants = participantsItems.ToArray();
		await db.Participants.Where(x => participants.Contains(x.Id)
			&& !db.Sessions.Any(s => s.ParticipantId == x.Id)).ExecuteDeleteAsync(ct);
	}

	/// <summary>
	/// Обробляє операцію «ReferencesAsync» для експерименту.
	/// </summary>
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

	/// <summary>
	/// Обробляє операцію «InterfacesAsync» для експерименту.
	/// </summary>
	public async Task InterfacesAsync(Guid[] ids, CancellationToken ct)
	{
		var tasks = await db.ExperimentTasks.Where(x => ids.Contains(x.ExperimentInterfaceId)).Select(x => x.Id)
			.ToArrayAsync(ct);
		await ReferencesAsync(tasks, ct);
		await db.ExperimentTaskSteps.Where(x => tasks.Contains(x.ExperimentTaskId)).ExecuteDeleteAsync(ct);
		await db.ExperimentTasks.Where(x => tasks.Contains(x.Id)).ExecuteDeleteAsync(ct);
		await db.ExperimentInterfaces.Where(x => ids.Contains(x.Id)).ExecuteDeleteAsync(ct);
	}

	#endregion
}
