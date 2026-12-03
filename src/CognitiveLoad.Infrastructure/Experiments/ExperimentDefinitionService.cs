using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CognitiveLoad.Application.Accounts;
using CognitiveLoad.Application.Experiments;
using CognitiveLoad.Application.HostedInterfaces;
using CognitiveLoad.Domain.Common;
using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CognitiveLoad.Infrastructure.Experiments;

public sealed class ExperimentDefinitionService(CognitiveLoadDbContext db, IHostedTemplateRegistry templates) : IExperimentDefinitionService
{
	private async Task<Experiment?> Find(Guid id, ClaimsPrincipal user, CancellationToken ct) =>
		await db.Experiments.Include(x => x.Interfaces).ThenInclude(x => x.Tasks).ThenInclude(x => x.Steps)
			.SingleOrDefaultAsync(x => x.Id == id && EF.Property<Guid?>(x, "OwnerAccountId") ==
				Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!), ct);

	private Experiment Validate(ExperimentDefinition value)
	{
		if (value is null || value.Interfaces is null || value.Interfaces.Any(x => x is null)
			|| value.Interfaces.Count is < 1 or > 5 || value.TextChangeMode is not (null or "wording" or "plan"))
			throw new DomainRuleViolationException("Додайте від одного до п’яти правильно заповнених інтерфейсів.");
		var candidate = Experiment.Create(value.Title, value.Description, DateTimeOffset.UtcNow);
		candidate.SetParticipationPolicy(value.IsPublic, value.AllowRepeatParticipation);
		candidate.SetGazeTrackingPolicy(value.GazeTrackingPolicy);
		candidate.SetPostTaskAssessmentPolicy(value.RequiresPostTaskAssessment ? PostTaskAssessmentPolicy.AfterEachTask : PostTaskAssessmentPolicy.Disabled);
		foreach (var (item, index) in value.Interfaces.Select((item, index) => (item, index)))
		{
			if (item.Tasks is null || item.Tasks.Any(x => x is null) || item.Tasks.Count is < 1 or > 20)
				throw new DomainRuleViolationException("Кожен інтерфейс повинен містити завдання.");
			if (item.DeliveryMode == InterfaceDeliveryMode.Hosted && !templates.List().Any(t => t.Key == item.HostedTemplateKey))
				throw new DomainRuleViolationException("Оберіть доступний вбудований шаблон.");
			var face = candidate.AddInterface(item.Name, null, item.DeliveryMode, item.StartUrl, item.HostedTemplateKey,
				"v1", index + 1, $"V{index + 1}");
			foreach (var (task, taskIndex) in item.Tasks.Select((task, taskIndex) => (task, taskIndex)))
			{
				if (task.Steps is null || task.Steps.Count is < 1 or > 100 || task.Steps.Any(s => s is null || string.IsNullOrWhiteSpace(s.Instruction)))
					throw new DomainRuleViolationException("Заповніть кожен пункт завдання. Максимум 100 пунктів.");
				var added = candidate.AddTask(face.Id, string.IsNullOrWhiteSpace(task.Title) ? item.Name : task.Title,
					task.Instructions ?? "", taskIndex + 1, TaskCompletionMode.ClientSignal, instructionMode: task.InstructionMode);
				foreach (var (step, stepIndex) in task.Steps.Select((step, stepIndex) => (step, stepIndex)))
					candidate.AddTaskStep(added.Id, stepIndex + 1, step.Instruction, step.IsRequired);
			}
		}
		candidate.Publish(DateTimeOffset.UtcNow);
		return candidate;
	}

	private sealed record Impact(Guid[] RemovedInterfaces, Guid[] ResetReferenceTasks, Guid[] ResetStepTasks,
		Guid[] RunInterfaces, bool TextChanged, List<string> Warnings);
	private static bool SourceChanged(ExperimentInterface previous, DefinitionInterface item) =>
		previous.DeliveryMode != item.DeliveryMode || previous.StartUrl != item.StartUrl?.Trim()
		|| previous.HostedTemplateKey != item.HostedTemplateKey;

	private static Impact Analyze(Experiment old, ExperimentDefinition next)
	{
		var warnings = new List<string>();
		var removed = old.Interfaces.Where(x => !next.Interfaces.Any(n => n.Id == x.Id)).Select(x => x.Id).ToArray();
		var references = new HashSet<Guid>(); var resetSteps = new HashSet<Guid>(); var runs = new HashSet<Guid>(removed);
		var allRuns = false; var textChanged = false;
		var known = old.Interfaces.Select(x => x.Id).ToHashSet();
		if (next.Interfaces.Where(x => x.Id.HasValue).Select(x => x.Id).Distinct().Count() != next.Interfaces.Count(x => x.Id.HasValue)
			|| next.Interfaces.Any(x => x.Id.HasValue && !known.Contains(x.Id.Value)))
			throw new DomainRuleViolationException("Інтерфейс не належить цьому експерименту або повторюється.");
		foreach (var item in next.Interfaces)
		{
			var previous = old.Interfaces.SingleOrDefault(x => x.Id == item.Id);
			if (previous is null) { allRuns = true; warnings.Add($"Додається інтерфейс «{item.Name}»: попередні проходження не містять повного нового плану."); continue; }
			if (SourceChanged(previous, item))
			{
				runs.Add(previous.Id); references.UnionWith(previous.Tasks.Select(x => x.Id));
				warnings.Add($"«{item.Name}»: змінюється сайт або шаблон. Його проходження й еталони буде видалено; дані інших інтерфейсів залишаться. Умови завершення завдання потрібно налаштувати заново.");
			}
			var taskIds = previous.Tasks.Select(t => t.Id).ToHashSet();
			if (item.Tasks.Any(t => t.Id.HasValue && !taskIds.Contains(t.Id.Value))
				|| item.Tasks.Where(t => t.Id.HasValue).Select(t => t.Id).Distinct().Count() != item.Tasks.Count(t => t.Id.HasValue))
				throw new DomainRuleViolationException("Завдання не належить інтерфейсу або повторюється.");
			if (!previous.Tasks.OrderBy(t => t.DefaultPresentationOrder).Select(t => (Guid?)t.Id).SequenceEqual(item.Tasks.Select(t => t.Id)))
			{
				allRuns = true; references.UnionWith(taskIds);
				warnings.Add($"«{item.Name}»: змінюється склад завдань.");
			}
			foreach (var task in item.Tasks)
			{
				var before = previous.Tasks.SingleOrDefault(t => t.Id == task.Id);
				if (before is null) continue;
				var steps = before.Steps.OrderBy(s => s.Order).ToArray();
				if (task.Steps.Any(s => s.Id.HasValue && !steps.Any(oldStep => oldStep.Id == s.Id))
					|| task.Steps.Where(s => s.Id.HasValue).Select(s => s.Id).Distinct().Count() != task.Steps.Count(s => s.Id.HasValue))
					throw new DomainRuleViolationException("Пункт не належить завданню або повторюється.");
				var structure = !steps.Select(s => (Guid?)s.Id).SequenceEqual(task.Steps.Select(s => s.Id))
					|| steps.Zip(task.Steps).Any(pair => pair.First.IsRequired != pair.Second.IsRequired);
				var text = before.Instructions != (task.Instructions ?? "").Trim()
					|| task.Steps.Any(s => s.Id.HasValue && steps.Single(x => x.Id == s.Id).Instruction != s.Instruction.Trim());
				textChanged |= text;
				if (structure || (text && next.TextChangeMode == "plan"))
				{
					allRuns = true; references.Add(before.Id); resetSteps.Add(before.Id);
					warnings.Add($"«{item.Name}»: змінюється план пунктів. Еталон цього завдання потрібно записати заново.");
				}
				if (before.InstructionMode != task.InstructionMode)
				{
					allRuns = true;
					warnings.Add($"«{item.Name}»: змінюється спосіб показу інструкції, що впливає на умови проходження.");
				}
			}
		}
		foreach (var id in removed) warnings.Add($"Видаляється інтерфейс «{old.Interfaces.Single(x => x.Id == id).Name}» з його еталонами та проходженнями. Дані інших інтерфейсів залишаться, якщо інших змін плану немає.");
		if (allRuns)
		{
			runs.UnionWith(known);
			warnings.Add("Усі попередні проходження цього експерименту, їхні вимірювання, результати й анкети буде видалено. Еталони незмінених завдань залишаться.");
		}
		if (old.GazeTrackingPolicy != next.GazeTrackingPolicy || old.RequiresPostTaskAssessment != next.RequiresPostTaskAssessment)
			warnings.Add("Налаштування погляду й анкети зміняться. Зібрані результати залишаться; відсутні старі дані не будуть додані заднім числом. Поточні незавершені проходження також отримають ці налаштування.");
		if (textChanged && next.TextChangeMode == "wording") warnings.Add("Підтверджено лише зміну формулювання: еталони та проходження зберігаються, якщо інших змін плану немає.");
		if (runs.Count > 0) warnings.Add("Вказане видалення стосується також незавершених проходжень.");
		if (warnings.Count == 0) warnings.Add("Змінюються лише назви, опис або доступ. Еталони й результати зберігаються.");
		return new(removed, references.ToArray(), resetSteps.ToArray(), runs.ToArray(), textChanged, warnings);
	}

	private async Task<object> Preview(Experiment old, ExperimentDefinition next, Impact impact, CancellationToken ct)
	{
		var allIds = old.Interfaces.Select(x => x.Id).ToArray();
		var executionIds = await db.SessionInterfaceExecutions.Where(x => allIds.Contains(x.ExperimentInterfaceId)).Select(x => x.Id).OrderBy(x => x).ToArrayAsync(ct);
		var tasks = old.Interfaces.SelectMany(x => x.Tasks).Select(x => x.Id).ToArray();
		var referenceIds = await db.ReferenceExecutions.Where(x => tasks.Contains(x.ExperimentTaskId)).Select(x => x.Id).OrderBy(x => x).ToArrayAsync(ct);
		var current = new { old.Title, old.Description, old.Status, old.GazeTrackingPolicy, old.RequiresPostTaskAssessment, old.IsPublic, old.AllowRepeatParticipation,
			Interfaces = old.Interfaces.OrderBy(x => x.DefaultPresentationOrder).Select(x => new { x.Id, x.Name, x.StartUrl, x.HostedTemplateKey, x.DeliveryMode,
				Tasks = x.Tasks.OrderBy(t => t.DefaultPresentationOrder).Select(t => new { t.Id, t.Title, t.Instructions, t.InstructionMode, Steps = t.Steps.OrderBy(s => s.Order).Select(s => new {s.Id,s.Instruction,s.IsRequired}) }) }) };
		var confirmationToken = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { current, next, executionIds, referenceIds }))));
		return new { confirmationToken, warnings = impact.Warnings, requiresTextDecision = impact.TextChanged && next.TextChangeMode is null,
			deletedInterfaceExecutions = await db.SessionInterfaceExecutions.CountAsync(x => impact.RunInterfaces.Contains(x.ExperimentInterfaceId), ct),
			deletedReferences = await db.ReferenceExecutions.CountAsync(x => impact.ResetReferenceTasks.Contains(x.ExperimentTaskId)
				|| db.ExperimentTasks.Any(t => t.Id == x.ExperimentTaskId && impact.RemovedInterfaces.Contains(t.ExperimentInterfaceId)), ct),
			destructive = impact.RunInterfaces.Length > 0 || impact.ResetReferenceTasks.Length > 0 || impact.RemovedInterfaces.Length > 0 };
	}

	public async Task<OperationResult> PreviewAsync(Guid id, ExperimentDefinition definition, ClaimsPrincipal user, CancellationToken ct)
	{
		Validate(definition);
		var old = await Find(id, user, ct);
		return old is null ? OperationResult.NotFound() : OperationResult.Ok(await Preview(old, definition, Analyze(old, definition), ct));
	}

	public async Task<OperationResult> ApplyAsync(Guid? id, ApplyDefinitionRequest request, ClaimsPrincipal user, CancellationToken ct)
	{
		var next = request.Definition; var candidate = Validate(next);
		await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
		if (id is null)
		{
			if (next.Interfaces.Any(x => x.Id.HasValue || x.Tasks.Any(t => t.Id.HasValue || t.Steps.Any(s => s.Id.HasValue))))
				return OperationResult.BadRequest(new { message = "Новий експеримент не може містити чужі ідентифікатори." });
			db.Add(candidate);
			db.Entry(candidate).Property<Guid?>("OwnerAccountId").CurrentValue = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
			await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
			return OperationResult.Ok(new { id = candidate.Id });
		}
		var old = await Find(id.Value, user, ct);
		if (old is null) return OperationResult.NotFound();
		var impact = Analyze(old, next);
		var preview = JsonSerializer.SerializeToElement(await Preview(old, next, impact, ct));
		if (preview.GetProperty("requiresTextDecision").GetBoolean())
			return OperationResult.BadRequest(new { message = "Вкажіть, чи змінюється лише формулювання, чи сам план завдання." });
		if (request.ConfirmationToken != preview.GetProperty("confirmationToken").GetString())
			return OperationResult.Json(new { message = "Дані або налаштування змінилися. Перегляньте наслідки ще раз і підтвердьте збереження." }, 409);
		var cleanup = new ExperimentDataDeletion(db);
		await cleanup.RunsAsync(impact.RunInterfaces, ct);
		await cleanup.ReferencesAsync(impact.ResetReferenceTasks, ct);
		await cleanup.InterfacesAsync(impact.RemovedInterfaces, ct);
		// Bulk deletions must not leave tracked deleted graph members scheduled for reinsertion.
		db.ChangeTracker.Clear();
		old = (await Find(id.Value, user, ct))!;
		db.Entry(old).CurrentValues.SetValues(new { candidate.Title, candidate.Description, candidate.GazeTrackingPolicy,
			candidate.RequiresPostTaskAssessment, candidate.PostTaskAssessmentPolicy, candidate.IsPublic, candidate.AllowRepeatParticipation });
		var candidates = candidate.Interfaces.OrderBy(x => x.DefaultPresentationOrder).ToArray();
		// Temporary unique names/orders allow renaming two conditions to each other's names in one save.
		await db.ExperimentInterfaces.Where(x => x.ExperimentId == old.Id).ExecuteUpdateAsync(s => s
			.SetProperty(x => x.Name, x => "revision-" + x.Id.ToString())
			.SetProperty(x => x.DefaultPresentationOrder, x => x.DefaultPresentationOrder + 100000), ct);
		for (var index = 0; index < next.Interfaces.Count; index++)
		{
			var input = next.Interfaces[index]; var validated = candidates[index];
			var face = old.Interfaces.SingleOrDefault(x => x.Id == input.Id);
			if (face is null)
			{
				db.Entry(validated).Property(x => x.ExperimentId).CurrentValue = old.Id;
				db.Entry(validated).Property(x => x.ConditionCode).CurrentValue = "I" + Guid.NewGuid().ToString("N")[..12];
				db.Add(validated); continue;
			}
			var sourceChanged = SourceChanged(face, input);
			db.Entry(face).CurrentValues.SetValues(new { validated.Name, validated.DeliveryMode, validated.StartUrl, validated.AllowedOrigin,
				validated.HostedTemplateKey, validated.DefaultPresentationOrder });
			db.Entry(face).Property(x => x.Name).IsModified = true;
			db.Entry(face).Property(x => x.DefaultPresentationOrder).IsModified = true;
			if (face.ConditionCode is null)
				db.Entry(face).Property(x => x.ConditionCode).CurrentValue = "I" + face.Id.ToString("N")[..12];
			var deletedTasks = face.Tasks.Where(t => !input.Tasks.Any(n => n.Id == t.Id)).Select(t => t.Id).ToArray();
			await db.ExperimentTaskSteps.Where(s => deletedTasks.Contains(s.ExperimentTaskId)).ExecuteDeleteAsync(ct);
			await db.ExperimentTasks.Where(t => deletedTasks.Contains(t.Id)).ExecuteDeleteAsync(ct);
			await db.ExperimentTasks.Where(t => t.ExperimentInterfaceId == face.Id).ExecuteUpdateAsync(s => s
				.SetProperty(t => t.DefaultPresentationOrder, t => t.DefaultPresentationOrder + 100000), ct);
			var validTasks = validated.Tasks.OrderBy(t => t.DefaultPresentationOrder).ToArray();
			for (var taskIndex = 0; taskIndex < input.Tasks.Count; taskIndex++)
			{
				var taskInput = input.Tasks[taskIndex]; var validTask = validTasks[taskIndex];
				var task = face.Tasks.SingleOrDefault(t => t.Id == taskInput.Id);
				if (task is null)
				{
					db.Entry(validTask).Property(x => x.ExperimentInterfaceId).CurrentValue = face.Id;
					db.Add(validTask); continue;
				}
				db.Entry(task).CurrentValues.SetValues(new { validTask.Title, validTask.Instructions, validTask.InstructionMode, validTask.DefaultPresentationOrder });
				db.Entry(task).Property(x => x.DefaultPresentationOrder).IsModified = true;
				if (sourceChanged)
					db.Entry(task).CurrentValues.SetValues(new { validTask.CompletionMode, validTask.CompletionRuleType,
						validTask.CompletionRuleJson, validTask.SignificantActionsJson, validTask.ErrorDefinitionsJson,
						validTask.ExpectedResultJson, validTask.ReferenceStateRouteJson,
						validTask.ReferenceMeaningfulActionCount, validTask.ReferenceMousePathLength });
				if (impact.ResetStepTasks.Contains(task.Id))
				{
					await db.ExperimentTaskSteps.Where(s => s.ExperimentTaskId == task.Id).ExecuteDeleteAsync(ct);
					foreach (var step in validTask.Steps)
					{
						db.Entry(step).Property(x => x.ExperimentTaskId).CurrentValue = task.Id; db.Add(step);
					}
				}
				else foreach (var step in task.Steps)
					db.Entry(step).Property(x => x.Instruction).CurrentValue = taskInput.Steps.Single(s => s.Id == step.Id).Instruction.Trim();
			}
		}
		await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
		return OperationResult.Ok(new { id = old.Id });
	}
}

