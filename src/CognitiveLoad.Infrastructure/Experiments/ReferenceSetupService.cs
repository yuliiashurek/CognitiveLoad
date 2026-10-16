using System.Text.Json;
using CognitiveLoad.Application.Common;
using CognitiveLoad.Application.Experiments;
using CognitiveLoad.Application.HostedInterfaces;
using CognitiveLoad.Domain.Common;
using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Infrastructure.Persistence;
using CognitiveLoad.Infrastructure.Telemetry;
using Microsoft.EntityFrameworkCore;

namespace CognitiveLoad.Infrastructure.Experiments;

public sealed class ReferenceSetupService(CognitiveLoadDbContext db, TimeProvider clock) : IReferenceSetupService
{
    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<ExternalTaskStepRuntimeView>>> GetRuntimeStepsAsync(
        IReadOnlyCollection<Guid> taskIds, CancellationToken ct)
    {
        if (taskIds.Count == 0) return new Dictionary<Guid, IReadOnlyList<ExternalTaskStepRuntimeView>>();
        var steps = await db.ExperimentTaskSteps.AsNoTracking()
            .Where(x => taskIds.Contains(x.ExperimentTaskId)).OrderBy(x => x.Order).ToListAsync(ct);
        var stepIds = steps.Select(x => x.Id).ToArray();
        var signatures = await db.TaskStepCompletionSignatures.AsNoTracking()
            .Where(x => stepIds.Contains(x.ExperimentTaskStepId) && x.Status == CompletionSignatureStatus.Confirmed)
            .OrderByDescending(x => x.Version).ToListAsync(ct);
        var latest = signatures.GroupBy(x => x.ExperimentTaskStepId).ToDictionary(x => x.Key, x => x.First());
        return steps.GroupBy(x => x.ExperimentTaskId).ToDictionary(
            x => x.Key,
            x => (IReadOnlyList<ExternalTaskStepRuntimeView>)x.Select(step =>
            {
                latest.TryGetValue(step.Id, out var signature);
                if (signature is not null && !ExternalResultRules.IsUsable(signature.RuleJson)) signature = null;
                return new ExternalTaskStepRuntimeView(step.Id, step.Order, step.Instruction, step.IsRequired,
                    signature?.RuleJson, signature?.Version, signature?.Confidence);
            }).ToArray());
    }

    public async Task<bool?> EvaluateParticipantExecutionAsync(Guid sessionTaskExecutionId, CancellationToken ct)
    {
        var execution = await db.SessionTaskExecutions.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == sessionTaskExecutionId, ct)
            ?? throw new ResourceNotFoundException("Task execution was not found.");
        var steps = await db.ExperimentTaskSteps.AsNoTracking()
            .Where(x => x.ExperimentTaskId == execution.ExperimentTaskId).OrderBy(x => x.Order).ToListAsync(ct);
        if (steps.Count == 0) return null;
        if (await db.SessionTaskStepResults.AnyAsync(x => x.SessionTaskExecutionId == sessionTaskExecutionId, ct))
            return await db.SessionTaskStepResults.Where(x => x.SessionTaskExecutionId == sessionTaskExecutionId)
                .AllAsync(x => x.Status == StepOutcomeStatus.Succeeded, ct);
        var events = await db.Set<CognitiveLoad.Domain.Telemetry.BrowserTelemetryEvent>().AsNoTracking()
            .Where(x => x.SessionTaskExecutionId == sessionTaskExecutionId)
            .OrderBy(x => x.SequenceNumber).ToListAsync(ct);
        var success = new Dictionary<Guid, string>();
        var failures = new Dictionary<Guid, int>();
        foreach (var telemetryEvent in events.Where(x => x.EventType is "state-changed" or "error"))
        {
            try
            {
                using var document = JsonDocument.Parse(telemetryEvent.Payload);
                var root = document.RootElement;
                if (!root.TryGetProperty("stepId", out var stepValue) || !Guid.TryParse(stepValue.GetString(), out var stepId)) continue;
                var kind = JsonText(root, "kind");
                if (kind == "participant-step-completed")
                    success[stepId] = root.TryGetProperty("semanticActions", out var actions) ? actions.GetRawText() : "[]";
                else if (kind is "failed-completion-attempt" or "verification-unconfirmed")
                    failures[stepId] = failures.GetValueOrDefault(stepId) + 1;
            }
            catch (JsonException) { }
        }
        foreach (var step in steps)
        {
            var succeeded = success.TryGetValue(step.Id, out var actualJson);
            actualJson ??= "[]";
            var referencePaths = await db.ReferenceStepPaths.AsNoTracking()
                .Where(x => x.ExperimentTaskStepId == step.Id && x.Status == ReferencePathStatus.Ready).ToListAsync(ct);
            var closest = referencePaths.Select(path => new { Path = path, Score = SemanticPathSimilarity(actualJson, path.SemanticActionsJson) })
                .OrderByDescending(x => x.Score).FirstOrDefault();
            var failedAttempts = failures.GetValueOrDefault(step.Id);
            var unknown = !succeeded && failedAttempts == 0;
            // Failure to observe completion is not proof of a critical participant error.
            var severity = events.Where(e => e.EventType == "error" && JsonText(e.Payload, "stepId") == step.Id.ToString())
                .Select(e => JsonText(e.Payload, "severity") switch { "Critical" => 3, "Major" => 2, "Minor" => 1, _ => 0 })
                .DefaultIfEmpty(0).Max();
            severity = Math.Max(severity, failedAttempts >= 3 ? 2 : failedAttempts > 0 ? 1 : 0);
            db.SessionTaskStepResults.Add(SessionTaskStepResult.Create(sessionTaskExecutionId, step.Id,
                succeeded ? StepOutcomeStatus.Succeeded : unknown ? StepOutcomeStatus.Pending : StepOutcomeStatus.Failed,
                closest?.Path.Id, closest?.Score, failedAttempts, severity, actualJson, clock.GetUtcNow()));
        }
        await db.SaveChangesAsync(ct);
        return steps.Where(x => x.IsRequired).All(x => success.ContainsKey(x.Id));
    }

    private static double SemanticPathSimilarity(string leftJson, string rightJson)
    {
        static string[] Actions(string json)
        {
            try
            {
                using var document = JsonDocument.Parse(json);
                return document.RootElement.EnumerateArray().Select(item => item.ValueKind == JsonValueKind.String
                    ? item.GetString() ?? "" : JsonText(item, "action") ?? "").Where(x => x.Length > 0).ToArray();
            }
            catch (JsonException) { return []; }
        }
        var left = Actions(leftJson); var right = Actions(rightJson);
        if (left.Length == 0 && right.Length == 0) return 1;
        if (left.Length == 0 || right.Length == 0) return 0;
        var lcs = new int[left.Length + 1, right.Length + 1];
        for (var i = 1; i <= left.Length; i++) for (var j = 1; j <= right.Length; j++)
            lcs[i, j] = string.Equals(left[i - 1], right[j - 1], StringComparison.OrdinalIgnoreCase)
                ? lcs[i - 1, j - 1] + 1 : Math.Max(lcs[i - 1, j], lcs[i, j - 1]);
        return 2d * lcs[left.Length, right.Length] / (left.Length + right.Length);
    }

    public async Task<ReferenceSetupView> RecordFromExecutionAsync(Guid taskId, Guid sessionTaskExecutionId, CancellationToken ct)
    {
        var execution = await db.SessionTaskExecutions.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == sessionTaskExecutionId && x.ExperimentTaskId == taskId, ct)
            ?? throw new ResourceNotFoundException("Completed task execution was not found for this task.");
        if (execution.Status != CognitiveLoad.Domain.Sessions.TaskExecutionStatus.Completed)
            throw new DomainRuleViolationException("Only a completed execution can become a reference.");
        var interfaceExecution = await db.SessionInterfaceExecutions.AsNoTracking()
            .SingleAsync(x => x.Id == execution.SessionInterfaceExecutionId, ct);
        var session = await db.Sessions.AsNoTracking().SingleAsync(x => x.Id == interfaceExecution.SessionId, ct);
        if (!session.IsVerification)
            throw new DomainRuleViolationException("Only a verification/researcher execution can become a reference.");

        var events = await db.Set<CognitiveLoad.Domain.Telemetry.BrowserTelemetryEvent>().AsNoTracking()
            .Where(x => x.SessionTaskExecutionId == sessionTaskExecutionId)
            .OrderBy(x => x.ClientWallClockAt).ThenBy(x => x.SequenceNumber).ToListAsync(ct);
        // One reviewed route per step forms the numerical baseline. Alternative recordings
        // remain available for outcome recognition, but must not inflate reference actions/path.
        var stepIds = await db.ExperimentTaskSteps.Where(x => x.ExperimentTaskId == taskId).Select(x => x.Id).ToArrayAsync(ct);
        var checkpoints = events.Where(x => x.EventType == "state-changed").Select(x => {
            using var doc = JsonDocument.Parse(x.Payload); var root = doc.RootElement;
            if (JsonText(root, "kind") != "reference-step-checkpoint" || !Guid.TryParse(JsonText(root, "stepId"), out var stepId)
                || !stepIds.Contains(stepId) || !root.TryGetProperty("semanticActions", out var semantic)) return null;
            var ended = DateTimeOffset.TryParse(JsonText(root, "resultObservedAt"), out var at) ? at : x.ClientWallClockAt;
            var actions = semantic.EnumerateArray().Select(action => JsonText(action, "action") ?? "configured-action").ToArray();
            return new { StepId = stepId, Ended = ended, Started = ended.AddMilliseconds(-JsonNumber(root, "durationMs")), Actions = actions };
        }).Where(x => x is not null).Select(x => x!).GroupBy(x => x.StepId)
            .Select(group => group.OrderBy(x => x.Actions.Length).ThenBy(x => x.Ended).First()).ToArray();
        var actions = events.Where(x => x.EventType == "meaningful-interaction")
            .Select(x => JsonText(x.Payload, "action") ?? "configured-action").ToArray();
        if (checkpoints.Length > 0) actions = checkpoints.OrderBy(x => x.Started).SelectMany(x => x.Actions).ToArray();
        if (actions.Length == 0)
            actions = ExternalReferenceActions.LegacyClicks(events).Select(_ => "control-click").ToArray();
        if (actions.Length == 0)
            throw new DomainRuleViolationException("Configure significant action selectors and repeat the researcher execution before recording a reference.");
        var navigation = events.Where(x => x.EventType is "state-changed" or "page-navigation")
            .Select(x => JsonText(x.Payload, x.EventType == "state-changed" ? "logicalStateId" : "pageKey"))
            .Where(x => !string.IsNullOrWhiteSpace(x)).Cast<string>().ToArray();
        if (navigation.Length == 0) navigation = ["external-task"];
        var interruptions = events.Where(e => e.EventType is "focus-lost" or "pointer-leave" or "document-stop" or "viewport-change").ToArray();
        DateTimeOffset? previousPointerAt = null;
        Guid? previousDocument = null;
        var pointerEvents = events.Where(x => x.EventType == "pointer"
            && (checkpoints.Length == 0 || checkpoints.Any(c => x.ClientWallClockAt >= c.Started && x.ClientWallClockAt <= c.Ended))).Select(x =>
        {
            using var document = JsonDocument.Parse(x.Payload);
            var root = document.RootElement;
            var interrupted = previousPointerAt.HasValue && (previousDocument != x.DocumentInstanceId
                || (checkpoints.Length > 0 && !checkpoints.Any(c => previousPointerAt.Value >= c.Started && x.ClientWallClockAt <= c.Ended))
                || interruptions.Any(e => e.ClientWallClockAt > previousPointerAt.Value && e.ClientWallClockAt <= x.ClientWallClockAt
                    && e.EventType is "focus-lost" or "pointer-leave" or "document-stop" or "viewport-change"));
            previousPointerAt = x.ClientWallClockAt; previousDocument = x.DocumentInstanceId;
            return new ReferenceMousePoint(JsonNumber(root, "clientX"), JsonNumber(root, "clientY"),
                JsonNumber(root, "normalizedX"), JsonNumber(root, "normalizedY"),
                JsonNumber(root, "viewportWidth"), JsonNumber(root, "viewportHeight"),
                JsonNumber(root, "devicePixelRatio", 1),
                (x.ClientWallClockAt - events[0].ClientWallClockAt).TotalMilliseconds, interrupted);
        }).ToArray();
        var view = await RecordAsync(taskId, new RecordReferenceCommand(
            execution.FinalStateJson ?? "{\"completed\":true}", actions, navigation, pointerEvents), ct);
        await PersistExternalStepArtifactsAsync(taskId, view.ReferenceExecutionId!.Value, events, ct);
        return view;
    }
    public async Task<ReferenceSetupView> GetAsync(Guid taskId, CancellationToken ct)
    {
        var (task, definition) = await DefinitionAsync(taskId, ct);
        var reference = await db.ReferenceExecutions.AsNoTracking()
            .Where(x => x.ExperimentTaskId == taskId)
            .OrderByDescending(x => x.RecordedAt)
            .FirstOrDefaultAsync(ct);
        var view = View(task, definition, reference);
        if (definition.DeliveryMode != InterfaceDeliveryMode.External) return view;
        var steps = await db.ExperimentTaskSteps.AsNoTracking().Where(x => x.ExperimentTaskId == taskId)
            .OrderBy(x => x.Order).ToListAsync(ct);
        var statuses = new List<ExternalReferenceStepStatusView>();
        foreach (var step in steps)
        {
            var pathCount = await db.ReferenceStepPaths.AsNoTracking().CountAsync(x =>
                x.ExperimentTaskStepId == step.Id && x.ReferenceExecutionId == (reference == null ? Guid.Empty : reference.Id)
                && x.Status == ReferencePathStatus.Ready, ct);
            var latestSignature = await db.TaskStepCompletionSignatures.AsNoTracking().Where(x =>
                x.ExperimentTaskStepId == step.Id).OrderByDescending(x => x.Version).FirstOrDefaultAsync(ct);
            var signature = reference is not null && latestSignature is not null
                && latestSignature.CreatedAt >= reference.RecordedAt && latestSignature.Status == CompletionSignatureStatus.Confirmed
                && ExternalResultRules.IsUsable(latestSignature.RuleJson);
            var hasRecorded = await db.ReferenceStepPaths.AsNoTracking().AnyAsync(x => x.ExperimentTaskStepId == step.Id
                && x.ReferenceExecutionId == (reference == null ? Guid.Empty : reference.Id), ct);
            statuses.Add(new(step.Id, step.Order, step.Instruction,
                pathCount > 0 && signature ? "Ready" : hasRecorded ? "Awaiting confirmation" : "Missing",
                pathCount, signature));
        }
        var ready = view.Ready && statuses.All(x => x.HasConfirmedSignature && x.ReadyPathCount > 0);
        return view with { StepStatuses = statuses, Ready = ready,
            Status = !ready && view.Ready ? "Потрібна перевірка умов результату" : view.Status };
    }

    public async Task<ReferenceSetupView> RecordAsync(Guid taskId, RecordReferenceCommand command, CancellationToken ct)
    {
        var (task, definition) = await DefinitionAsync(taskId, ct);
        var survey = SurveyReferenceProtocol.IsSurvey(definition.HostedTemplateKey);
        if (definition.DeliveryMode == InterfaceDeliveryMode.Hosted && !survey)
            throw new DomainRuleViolationException("Reference recording is not configured for this Hosted template.");
        if (survey && !SurveyReferenceProtocol.MatchesExpected(task.ExpectedResultJson, command.ActualFinalStateJson))
            throw new DomainRuleViolationException("The recorded final state does not match the expected task result.");
        if (command.SignificantActions.Count is < 1 or > 500
            || command.SignificantActions.Any(x => string.IsNullOrWhiteSpace(x) || x.Length > 200
                || (survey && !SurveyReferenceProtocol.SignificantActions.Contains(x))))
            throw new DomainRuleViolationException("Reference actions contain an unknown or invalid semantic action.");
        if (command.NavigationStates.Count is < 1 or > 500
            || command.NavigationStates.Any(x => string.IsNullOrWhiteSpace(x) || x.Length > 256
                || (survey && !SurveyReferenceProtocol.NavigationStates.Contains(x))))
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
            if (current.BreakBefore || current.OffsetMs - previous.OffsetMs > 2000
                || current.ViewportWidth != previous.ViewportWidth || current.ViewportHeight != previous.ViewportHeight
                || current.DevicePixelRatio != previous.DevicePixelRatio) continue;
            rawDistance += Math.Sqrt(Math.Pow(current.X - previous.X, 2) + Math.Pow(current.Y - previous.Y, 2));
            normalizedDistance += Math.Sqrt(Math.Pow(current.NormalizedX - previous.NormalizedX, 2)
                + Math.Pow(current.NormalizedY - previous.NormalizedY, 2));
        }
        if (!double.IsFinite(rawDistance) || rawDistance <= 0
            || !double.IsFinite(normalizedDistance) || normalizedDistance <= 0)
            throw new DomainRuleViolationException("Move the pointer while recording the reference execution.");
        var firstPoint = command.MouseTrajectory[0];
        var reference = ReferenceExecution.Record(task.Id, ArtifactKey(definition),
            ArtifactVersion(definition),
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
        var paths = await db.ReferenceStepPaths
            .Where(x => x.ReferenceExecutionId == referenceExecutionId)
            .ToListAsync(ct);
        var stepIds = paths.Select(x => x.ExperimentTaskStepId).Distinct().ToArray();
        var proposed = await db.TaskStepCompletionSignatures
            .Where(x => stepIds.Contains(x.ExperimentTaskStepId) && x.CreatedAt >= reference.RecordedAt)
            .OrderByDescending(x => x.Version).ToListAsync(ct);
        if (definition.DeliveryMode == InterfaceDeliveryMode.External) {
            var required = await db.ExperimentTaskSteps.Where(x => x.ExperimentTaskId == taskId)
                .Select(x => x.Id).ToArrayAsync(ct);
            if (required.Any(id => !stepIds.Contains(id) || !proposed.Any(x => x.ExperimentTaskStepId == id
                    && ExternalResultRules.IsReviewed(x.RuleJson))))
                throw new DomainRuleViolationException("Кожен пункт потребує записаного шляху та перевіреної умови результату. Старі або неповні знімки потрібно записати повторно.");
        }
        reference.Confirm(clock.GetUtcNow());
        foreach (var path in paths.Where(x => x.Status == ReferencePathStatus.AwaitingConfirmation)) path.Confirm();
        foreach (var signature in proposed.GroupBy(x => x.ExperimentTaskStepId).Select(x => x.First()))
            if (signature.Status == CompletionSignatureStatus.Proposed) signature.Confirm(clock.GetUtcNow());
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
        var externalTaskIds = await (from task in db.ExperimentTasks.AsNoTracking()
            join definition in db.ExperimentInterfaces.AsNoTracking() on task.ExperimentInterfaceId equals definition.Id
            where definition.ExperimentId == experimentId && definition.DeliveryMode == InterfaceDeliveryMode.External
            select task.Id).ToArrayAsync(ct);
        foreach (var taskId in externalTaskIds)
        {
            var setup = await GetAsync(taskId, ct);
            var stepIds = await db.ExperimentTaskSteps.AsNoTracking().Where(x => x.ExperimentTaskId == taskId)
                .Select(x => x.Id).ToArrayAsync(ct);
            // Legacy External definitions without structured steps keep their original behavior.
            // New Admin flow always creates steps and is gated by the checks below.
            if (stepIds.Length == 0) continue;
            if (!setup.Ready)
                throw new DomainRuleViolationException("Еталон потребує повного запису й підтверджених умов результату для всіх пунктів.");
            foreach (var stepId in stepIds)
            {
                var readyPath = await db.ReferenceStepPaths.AsNoTracking().AnyAsync(x =>
                    x.ExperimentTaskStepId == stepId && x.Status == ReferencePathStatus.Ready, ct);
                var signature = await db.TaskStepCompletionSignatures.AsNoTracking().AnyAsync(x =>
                    x.ExperimentTaskStepId == stepId && x.Status == CompletionSignatureStatus.Confirmed, ct);
                if (!readyPath || !signature)
                    throw new DomainRuleViolationException($"External task step '{stepId}' needs a confirmed reference path and completion signature.");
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
        reference.HostedTemplateKey == ArtifactKey(definition)
        && reference.InterfaceVersion == ArtifactVersion(definition)
        && (!SurveyReferenceProtocol.IsSurvey(definition.HostedTemplateKey)
            || SurveyReferenceProtocol.MatchesExpected(task.ExpectedResultJson, reference.ExpectedResultJson))
        && reference.MouseCoordinateSystem == MouseCoordinateSystem.NormalizedViewport;

    private static ReferenceSetupView View(ExperimentTask task, ExperimentInterface definition, ReferenceExecution? reference)
    {
        var survey = SurveyReferenceProtocol.IsSurvey(definition.HostedTemplateKey);
        var external = definition.DeliveryMode == InterfaceDeliveryMode.External;
        var expected = external || survey && SurveyReferenceProtocol.MatchesExpected(SurveyReferenceProtocol.ExpectedFinalState, task.ExpectedResultJson);
        var navigationConfigured = external || survey && task.ReferenceStateRouteJson.Contains("GeneralSettings", StringComparison.Ordinal)
            && task.ReferenceStateRouteJson.Contains("QuestionsList", StringComparison.Ordinal);
        var current = reference is not null && MatchesDefinition(task, definition, reference);
        var ready = expected && (external || survey) && current && reference!.ConfirmedAt.HasValue
            && reference.ActionCount > 0 && reference.MousePathLength > 0 && task.InactivityThresholdMs > 0
            && navigationConfigured;
        var status = ready ? "Ready" : reference is null ? "Missing" : !current ? "Stale"
            : reference.ConfirmedAt is null ? "Recorded — awaiting confirmation" : "Incomplete";
        return new(definition.ExperimentId, task.Id, definition.Id, task.Title, task.Instructions,
            definition.HostedTemplateKey ?? ArtifactKey(definition), definition.VersionLabel,
            survey ? SurveyReferenceProtocol.Version : "external-reference-1.0",
            task.ExpectedResultJson, expected, external || survey, external || survey, navigationConfigured, task.InactivityThresholdMs,
            ready, status, reference?.Id, reference?.ActionCount, reference?.MousePathLength,
            reference?.MouseCoordinateSystem.ToString(), reference?.RawMousePathLength,
            reference?.ViewportWidth, reference?.ViewportHeight, reference?.DevicePixelRatio,
            reference?.RecordedAt, reference?.ConfirmedAt,
            reference is null ? [] : JsonSerializer.Deserialize<string[]>(reference.ActionsJson) ?? [],
            reference is null ? [] : JsonSerializer.Deserialize<string[]>(reference.NavigationJson) ?? [],
            reference?.ActualResultJson);
    }

    private static string ArtifactKey(ExperimentInterface definition) =>
        definition.HostedTemplateKey ?? $"external:{definition.AllowedOrigin}";

    private static string ArtifactVersion(ExperimentInterface definition) =>
        SurveyReferenceProtocol.IsSurvey(definition.HostedTemplateKey)
            ? SurveyReferenceProtocol.ArtifactVersion(definition.VersionLabel)
            : definition.VersionLabel + "|measurement-2";

    private static string? JsonText(string json, string property)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() : null;
    }

    private static double JsonNumber(JsonElement root, string property, double fallback = 0) =>
        root.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number) ? number : fallback;

    private async Task PersistExternalStepArtifactsAsync(Guid taskId, Guid referenceExecutionId,
        IReadOnlyCollection<CognitiveLoad.Domain.Telemetry.BrowserTelemetryEvent> events, CancellationToken ct)
    {
        var stepIds = await db.ExperimentTaskSteps.AsNoTracking().Where(x => x.ExperimentTaskId == taskId)
            .Select(x => x.Id).ToArrayAsync(ct);
        if (stepIds.Length == 0) return;
        var captures = new List<StepCapture>();
        var legacyClicks = ExternalReferenceActions.LegacyClicks(events);
        foreach (var telemetryEvent in events.Where(x => x.EventType == "state-changed"))
        {
            try
            {
                using var document = JsonDocument.Parse(telemetryEvent.Payload);
                var root = document.RootElement;
                if (JsonText(root, "kind") != "reference-step-checkpoint"
                    || !root.TryGetProperty("stepId", out var stepValue)
                    || !Guid.TryParse(stepValue.GetString(), out var stepId) || !stepIds.Contains(stepId)
                    || !root.TryGetProperty("before", out var before) || !root.TryGetProperty("after", out var after)) continue;
                var pathIndex = root.TryGetProperty("pathIndex", out var pathValue) && pathValue.TryGetInt32(out var index) ? index : 1;
                var actionsJson = root.TryGetProperty("semanticActions", out var actionValue) ? actionValue.GetRawText() : "[]";
                var signatureJson = root.TryGetProperty("detectedSignature", out var detected)
                    && detected.TryGetProperty("rule", out var rule) ? rule.GetRawText() : "{}";
                var durationMs = JsonNumber(root, "durationMs");
                if (actionsJson == "[]" && legacyClicks.Count > 0)
                    actionsJson = JsonSerializer.Serialize(legacyClicks.Where(click =>
                        click.ClientWallClockAt >= telemetryEvent.ClientWallClockAt.AddMilliseconds(-durationMs)
                        && click.ClientWallClockAt <= telemetryEvent.ClientWallClockAt)
                        .Select(_ => new { action = "control-click" }));
                captures.Add(new StepCapture(stepId, pathIndex, telemetryEvent.ClientWallClockAt,
                    before.GetRawText(), after.GetRawText(), actionsJson, signatureJson, durationMs));
            }
            catch (JsonException) { }
        }
        foreach (var capture in captures.GroupBy(x => new { x.StepId, x.PathIndex }).Select(x => x.Last()))
        {
            var path = ReferenceStepPath.Start(referenceExecutionId, capture.StepId, capture.PathIndex, capture.At);
            var actionCount = JsonDocument.Parse(capture.ActionsJson).RootElement.GetArrayLength();
            path.Finish(capture.ActionsJson, actionCount, capture.DurationMs, capture.At);
            db.ReferenceStepPaths.Add(path);
            db.ReferenceCheckpoints.Add(CreateCheckpoint(path.Id, ReferenceCheckpointType.Start, 1, capture.At, capture.BeforeJson));
            db.ReferenceCheckpoints.Add(CreateCheckpoint(path.Id, ReferenceCheckpointType.Completion, 2, capture.At, capture.AfterJson));
        }
        foreach (var group in captures.GroupBy(x => x.StepId))
        {
            var commonRule = CommonSignature(group.Select(x => x.SignatureJson).ToArray());
            var version = await db.TaskStepCompletionSignatures.Where(x => x.ExperimentTaskStepId == group.Key)
                .Select(x => (int?)x.Version).MaxAsync(ct) ?? 0;
            db.TaskStepCompletionSignatures.Add(TaskStepCompletionSignature.Propose(group.Key, version + 1,
                commonRule, 0, clock.GetUtcNow())); // No invented statistical confidence from a single recording.
        }
        await db.SaveChangesAsync(ct);
    }

    private static ReferenceCheckpoint CreateCheckpoint(Guid pathId, ReferenceCheckpointType type, int sequence,
        DateTimeOffset at, string stateJson)
    {
        using var document = JsonDocument.Parse(stateJson);
        var root = document.RootElement;
        var viewport = root.GetProperty("viewport");
        var scroll = root.GetProperty("scroll");
        return ReferenceCheckpoint.Capture(pathId, type, sequence, at,
            JsonText(root, "origin") ?? "https://invalid.local",
            JsonText(root, "pathname") ?? "/",
            JsonText(root, "title"),
            viewport.GetProperty("width").GetInt32(), viewport.GetProperty("height").GetInt32(),
            viewport.GetProperty("devicePixelRatio").GetDouble(),
            scroll.GetProperty("x").GetDouble(), scroll.GetProperty("y").GetDouble(),
            stateJson, root.TryGetProperty("semantic", out var semantic) ? semantic.GetRawText() : "{}");
    }

    internal static string CommonSignature(IReadOnlyList<string> rules)
    {
        return ExternalResultRules.Alternatives(rules);
    }

    private static string? JsonText(JsonElement root, string property) =>
        root.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private sealed record StepCapture(Guid StepId, int PathIndex, DateTimeOffset At,
        string BeforeJson, string AfterJson, string ActionsJson, string SignatureJson, double DurationMs);
}
