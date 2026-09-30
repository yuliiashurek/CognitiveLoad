using System.Text.Json;
using CognitiveLoad.Application.Common;
using CognitiveLoad.Application.Experiments;
using CognitiveLoad.Application.HostedInterfaces;
using CognitiveLoad.Domain.Common;
using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CognitiveLoad.Infrastructure.Experiments;

public sealed class ReferenceSetupService(CognitiveLoadDbContext db, TimeProvider clock) : IReferenceSetupService
{
    public async Task<ReferenceSetupView> GetAsync(Guid taskId, CancellationToken ct)
    {
        var (task, definition) = await DefinitionAsync(taskId, ct);
        var reference = await db.ReferenceExecutions.AsNoTracking()
            .Where(x => x.ExperimentTaskId == taskId)
            .OrderByDescending(x => x.RecordedAt)
            .FirstOrDefaultAsync(ct);
        return View(task, definition, reference);
    }

    public async Task<ReferenceSetupView> RecordAsync(Guid taskId, RecordReferenceCommand command, CancellationToken ct)
    {
        var (task, definition) = await DefinitionAsync(taskId, ct);
        if (!SurveyReferenceProtocol.IsSurvey(definition.HostedTemplateKey))
            throw new DomainRuleViolationException("Reference recording is available for the fixed Hosted survey pilot only.");
        if (!SurveyReferenceProtocol.MatchesExpected(task.ExpectedResultJson, command.ActualFinalStateJson))
            throw new DomainRuleViolationException("The recorded final state does not match the expected task result.");
        if (command.SignificantActions.Count is < 1 or > 500
            || command.SignificantActions.Any(x => !SurveyReferenceProtocol.SignificantActions.Contains(x)))
            throw new DomainRuleViolationException("Reference actions contain an unknown or invalid semantic action.");
        if (command.NavigationStates.Count is < 1 or > 500
            || command.NavigationStates.Any(x => !SurveyReferenceProtocol.NavigationStates.Contains(x)))
            throw new DomainRuleViolationException("Reference navigation contains an unknown logical state.");
        if (command.MouseTrajectory.Count is < 2 or > 20_000 || command.MouseTrajectory.Any(x =>
            !double.IsFinite(x.X) || !double.IsFinite(x.Y)
            || !double.IsFinite(x.NormalizedX) || x.NormalizedX is < 0 or > 1
            || !double.IsFinite(x.NormalizedY) || x.NormalizedY is < 0 or > 1
            || !double.IsFinite(x.ViewportWidth) || x.ViewportWidth <= 0
            || !double.IsFinite(x.ViewportHeight) || x.ViewportHeight <= 0
            || !double.IsFinite(x.DevicePixelRatio) || x.DevicePixelRatio <= 0
            || !double.IsFinite(x.OffsetMs) || x.OffsetMs < 0
            || Math.Abs(x.NormalizedX - x.X / x.ViewportWidth) > 0.001
            || Math.Abs(x.NormalizedY - x.Y / x.ViewportHeight) > 0.001))
            throw new DomainRuleViolationException("A bounded numeric mouse trajectory is required.");
        double rawDistance = 0, normalizedDistance = 0;
        for (var i = 1; i < command.MouseTrajectory.Count; i++)
        {
            var previous = command.MouseTrajectory[i - 1];
            var current = command.MouseTrajectory[i];
            if (current.OffsetMs < previous.OffsetMs)
                throw new DomainRuleViolationException("Reference mouse timestamps must be monotonic.");
            rawDistance += Math.Sqrt(Math.Pow(current.X - previous.X, 2) + Math.Pow(current.Y - previous.Y, 2));
            normalizedDistance += Math.Sqrt(Math.Pow(current.NormalizedX - previous.NormalizedX, 2)
                + Math.Pow(current.NormalizedY - previous.NormalizedY, 2));
        }
        if (!double.IsFinite(rawDistance) || rawDistance <= 0
            || !double.IsFinite(normalizedDistance) || normalizedDistance <= 0)
            throw new DomainRuleViolationException("Move the pointer while recording the reference execution.");
        var firstPoint = command.MouseTrajectory[0];
        var reference = ReferenceExecution.Record(task.Id, definition.HostedTemplateKey!,
            SurveyReferenceProtocol.ArtifactVersion(definition.VersionLabel),
            task.ExpectedResultJson, command.ActualFinalStateJson,
            JsonSerializer.Serialize(command.SignificantActions), JsonSerializer.Serialize(command.NavigationStates),
            JsonSerializer.Serialize(command.MouseTrajectory), command.SignificantActions.Count,
            normalizedDistance, rawDistance, MouseCoordinateSystem.NormalizedViewport,
            checked((int)Math.Round(firstPoint.ViewportWidth)), checked((int)Math.Round(firstPoint.ViewportHeight)),
            firstPoint.DevicePixelRatio, clock.GetUtcNow());
        db.ReferenceExecutions.Add(reference);
        await db.SaveChangesAsync(ct);
        return View(task, definition, reference);
    }

    public async Task<ReferenceSetupView> ConfirmAsync(Guid taskId, Guid referenceExecutionId, CancellationToken ct)
    {
        var (task, definition) = await DefinitionAsync(taskId, ct);
        var reference = await db.ReferenceExecutions.SingleOrDefaultAsync(x => x.Id == referenceExecutionId
            && x.ExperimentTaskId == taskId, ct)
            ?? throw new ResourceNotFoundException("Reference execution was not found for this task.");
        if (!MatchesDefinition(task, definition, reference))
            throw new DomainRuleViolationException("Reference execution is stale for the current task/interface version.");
        if (await db.ReferenceExecutions.AnyAsync(x => x.ExperimentTaskId == taskId
            && x.RecordedAt > reference.RecordedAt, ct))
            throw new DomainRuleViolationException("A newer reference execution was recorded; review that one instead.");
        reference.Confirm(clock.GetUtcNow());
        await db.SaveChangesAsync(ct);
        return View(task, definition, reference);
    }

    public async Task EnsureExperimentReadyAsync(Guid experimentId, CancellationToken ct)
    {
        var experiment = await db.Experiments.AsNoTracking().SingleAsync(x => x.Id == experimentId, ct);
        var definitions = await db.ExperimentInterfaces.AsNoTracking()
            .Where(x => x.ExperimentId == experimentId && (x.HostedTemplateKey == SurveyReferenceProtocol.VariantAKey
                || x.HostedTemplateKey == SurveyReferenceProtocol.VariantBKey)).ToListAsync(ct);
        if (experiment.IsPilot && definitions.Count > 0 && (definitions.Count != 2
            || definitions.Select(x => x.HostedTemplateKey).Distinct().Count() != 2))
            throw new DomainRuleViolationException("Survey pilot requires one A and one B interface.");
        foreach (var definition in definitions)
        {
            var taskIds = await db.ExperimentTasks.AsNoTracking()
                .Where(x => x.ExperimentInterfaceId == definition.Id).Select(x => x.Id).ToListAsync(ct);
            if (taskIds.Count != 1)
                throw new DomainRuleViolationException("Each survey variant requires exactly one task.");
            foreach (var taskId in taskIds)
            {
                var setup = await GetAsync(taskId, ct);
                if (!setup.Ready)
                    throw new DomainRuleViolationException($"Reference setup is incomplete for task '{taskId}'. Record and confirm it before issuing an access link.");
            }
        }
    }

    private async Task<(ExperimentTask Task, ExperimentInterface Definition)> DefinitionAsync(Guid taskId, CancellationToken ct)
    {
        var task = await db.ExperimentTasks.AsNoTracking().SingleOrDefaultAsync(x => x.Id == taskId, ct)
            ?? throw new ResourceNotFoundException("Task was not found.");
        var definition = await db.ExperimentInterfaces.AsNoTracking().SingleAsync(x => x.Id == task.ExperimentInterfaceId, ct);
        return (task, definition);
    }

    private static bool MatchesDefinition(ExperimentTask task, ExperimentInterface definition, ReferenceExecution reference) =>
        reference.HostedTemplateKey == definition.HostedTemplateKey
        && reference.InterfaceVersion == SurveyReferenceProtocol.ArtifactVersion(definition.VersionLabel)
        && SurveyReferenceProtocol.MatchesExpected(task.ExpectedResultJson, reference.ExpectedResultJson)
        && reference.MouseCoordinateSystem == MouseCoordinateSystem.NormalizedViewport;

    private static ReferenceSetupView View(ExperimentTask task, ExperimentInterface definition, ReferenceExecution? reference)
    {
        var survey = SurveyReferenceProtocol.IsSurvey(definition.HostedTemplateKey);
        var expected = survey && SurveyReferenceProtocol.MatchesExpected(SurveyReferenceProtocol.ExpectedFinalState, task.ExpectedResultJson);
        var navigationConfigured = survey && task.ReferenceStateRouteJson.Contains("GeneralSettings", StringComparison.Ordinal)
            && task.ReferenceStateRouteJson.Contains("QuestionsList", StringComparison.Ordinal);
        var current = reference is not null && MatchesDefinition(task, definition, reference);
        var ready = expected && current && reference!.ConfirmedAt.HasValue
            && reference.ActionCount > 0 && reference.MousePathLength > 0 && task.InactivityThresholdMs > 0
            && navigationConfigured;
        var status = ready ? "Ready" : reference is null ? "Missing" : !current ? "Stale"
            : reference.ConfirmedAt is null ? "Recorded — awaiting confirmation" : "Incomplete";
        return new(definition.ExperimentId, task.Id, definition.Id, task.Title, task.Instructions,
            definition.HostedTemplateKey, definition.VersionLabel, SurveyReferenceProtocol.Version,
            task.ExpectedResultJson, expected, survey, survey, navigationConfigured, task.InactivityThresholdMs,
            ready, status, reference?.Id, reference?.ActionCount, reference?.MousePathLength,
            reference?.MouseCoordinateSystem.ToString(), reference?.RawMousePathLength,
            reference?.ViewportWidth, reference?.ViewportHeight, reference?.DevicePixelRatio,
            reference?.RecordedAt, reference?.ConfirmedAt,
            reference is null ? [] : JsonSerializer.Deserialize<string[]>(reference.ActionsJson) ?? [],
            reference is null ? [] : JsonSerializer.Deserialize<string[]>(reference.NavigationJson) ?? [],
            reference?.ActualResultJson);
    }
}
