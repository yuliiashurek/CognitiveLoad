using CognitiveLoad.Domain.Common;
using CognitiveLoad.Domain.Experiments;

namespace CognitiveLoad.ArchitectureTests.Domain;

public class ExperimentInvariantTests
{
	private static readonly DateTimeOffset Now = new(2026, 8, 25, 12, 0, 0, TimeSpan.Zero);

	#region Публічні методи

	/// <summary>
	/// Перевіряє сценарій «Publish_requires_an_interface_with_a_task».
	/// </summary>
	[Fact]
	public void Publish_requires_an_interface_with_a_task()
	{
		var experiment = Experiment.Create("Research", null, Now);
		Assert.Throws<DomainRuleViolationException>(() => experiment.Publish(Now.AddMinutes(1)));
		var experimentInterface = experiment.AddInterface("Simple UI", null, "https://example.test/simple", "v1", 1);
		Assert.Throws<DomainRuleViolationException>(() => experiment.Publish(Now.AddMinutes(1)));
		experiment.AddTask(experimentInterface.Id, "Find an item", "Find and select the requested item.", 1,
			TaskCompletionMode.ManualConfirmation);
		experiment.Publish(Now.AddMinutes(1));
		Assert.Equal(ExperimentStatus.Published, experiment.Status);
	}

	/// <summary>
	/// Перевіряє сценарій «Published_definition_is_immutable».
	/// </summary>
	[Fact]
	public void Published_definition_is_immutable()
	{
		var experiment = CreatePublishedExperiment();
		Assert.Throws<DomainRuleViolationException>(() => experiment.UpdateDetails("Changed", null));
		Assert.Throws<DomainRuleViolationException>(() => experiment.AddInterface("Another UI", null,
			"https://example.test/other", "v1", 2));
		var existing = experiment.Interfaces.Single();
		Assert.Throws<DomainRuleViolationException>(() => experiment.UpdateInterface(existing.Id, existing.Name,
			existing.Description, InterfaceDeliveryMode.Hosted, null, "cognitive-load-demo-v1", existing.VersionLabel,
			existing.DefaultPresentationOrder));
	}

	/// <summary>
	/// Перевіряє сценарій «Access_link_requires_a_published_experiment_and_sha256_hash».
	/// </summary>
	[Fact]
	public void Access_link_requires_a_published_experiment_and_sha256_hash()
	{
		var draft = Experiment.Create("Draft", null, Now);
		Assert.Throws<DomainRuleViolationException>(() => draft.IssueAccessLink(new byte[32], Now));
		var published = CreatePublishedExperiment();
		Assert.Throws<DomainRuleViolationException>(() => published.IssueAccessLink(new byte[31], Now.AddMinutes(2)));
		var link = published.IssueAccessLink(new byte[32], Now.AddMinutes(2));
		Assert.True(link.IsUsableAt(Now.AddMinutes(3)));
	}

	/// <summary>
	/// Перевіряє сценарій «Interface_default_orders_are_unique_inside_experiment».
	/// </summary>
	[Fact]
	public void Interface_default_orders_are_unique_inside_experiment()
	{
		var experiment = Experiment.Create("Research", null, Now);
		experiment.AddInterface("First UI", null, "https://example.test/first", "v1", 1);
		Assert.Throws<DomainRuleViolationException>(() => experiment.AddInterface("Second UI", null,
			"https://example.test/second", "v1", 1));
	}

	/// <summary>
	/// Перевіряє сценарій «External_interface_requires_url_and_forbids_hosted_template».
	/// </summary>
	[Fact]
	public void External_interface_requires_url_and_forbids_hosted_template()
	{
		var experiment = Experiment.Create("Research", null, Now);
		Assert.Throws<DomainRuleViolationException>(() => experiment.AddInterface("Invalid", null,
			InterfaceDeliveryMode.External, null, null, "v1", 1));
		Assert.Throws<DomainRuleViolationException>(() => experiment.AddInterface("Invalid", null,
			InterfaceDeliveryMode.External, "https://example.test", "cognitive-load-demo-v1", "v1", 1));
	}

	/// <summary>
	/// Перевіряє сценарій «External_interface_derives_and_enforces_allowed_origin».
	/// </summary>
	[Fact]
	public void External_interface_derives_and_enforces_allowed_origin()
	{
		var experiment = Experiment.Create("Research", null, Now);
		var definition = experiment.AddInterface("External", null, InterfaceDeliveryMode.External,
			"https://example.test/catalog/item?source=study#details", null, "v1", 1);
		Assert.Equal("https://example.test", definition.AllowedOrigin);
		Assert.True(definition.TrackingEnabled);
		Assert.Throws<DomainRuleViolationException>(() => experiment.AddInterface("Other", null,
			InterfaceDeliveryMode.External, "https://example.test/page", null, "v1", 2,
			allowedOrigin: "https://different.test"));
	}

	/// <summary>
	/// Перевіряє сценарій «External_task_keeps_completion_and_semantic_configuration».
	/// </summary>
	[Fact]
	public void External_task_keeps_completion_and_semantic_configuration()
	{
		var experiment = Experiment.Create("Research", null, Now);
		var definition = experiment.AddInterface("External", null, "https://example.test/", "v1", 1);
		var task = experiment.AddTask(definition.Id, "Find item", "Open and select it", 1,
			TaskCompletionMode.ClientSignal, completionRuleType: TaskCompletionRuleType.ElementClick,
			completionRuleJson: "{\"selector\":\"[data-testid='finish']\"}",
			significantActionsJson: "[{\"selector\":\"[data-testid='finish']\",\"action\":\"finish\"}]",
			errorDefinitionsJson: "[{\"selector\":\".error\",\"severity\":\"minor\"}]");
		Assert.Equal(TaskCompletionRuleType.ElementClick, task.CompletionRuleType);
		Assert.Contains("data-testid", task.CompletionRuleJson);
		Assert.Contains("finish", task.SignificantActionsJson);
		Assert.Contains("minor", task.ErrorDefinitionsJson);
	}

	/// <summary>
	/// Перевіряє сценарій «External_task_steps_are_ordered_entities_and_immutable_after_publish».
	/// </summary>
	[Fact]
	public void External_task_steps_are_ordered_entities_and_immutable_after_publish()
	{
		var experiment = Experiment.Create("Research", null, Now);
		var definition = experiment.AddInterface("External", null, "https://example.test/", "v1", 1);
		var task = experiment.AddTask(definition.Id, "Create report", "Follow the steps", 1,
			TaskCompletionMode.ClientSignal, instructionMode: TaskInstructionMode.StepByStep);
		var first = experiment.AddTaskStep(task.Id, 1, "Create the report");
		experiment.AddTaskStep(task.Id, 2, "Save the report");
		Assert.Equal(TaskInstructionMode.StepByStep, task.InstructionMode);
		Assert.Equal([1, 2], task.Steps.OrderBy(GetOrder).Select(GetOrder));
		Assert.Throws<DomainRuleViolationException>(() => experiment.AddTaskStep(task.Id, 2, "Duplicate"));
		experiment.Publish(Now.AddMinutes(1));
		Assert.Throws<DomainRuleViolationException>(() => experiment.UpdateTaskStep(task.Id, first.Id, 1, "Changed",
			true));
	}

	/// <summary>
	/// Перевіряє сценарій «Published_task_allows_copy_revision_without_changing_step_structure».
	/// </summary>
	[Fact]
	public void Published_task_allows_copy_revision_without_changing_step_structure()
	{
		var experiment = Experiment.Create("Research", null, Now);
		var definition = experiment.AddInterface("External", null, "https://example.test/", "v1", 1);
		var task = experiment.AddTask(definition.Id, "Old title", "Old instructions", 1,
			TaskCompletionMode.ClientSignal);
		var step = experiment.AddTaskStep(task.Id, 1, "Old step", true);
		experiment.Publish(Now.AddMinutes(1));
		experiment.ReviseTaskPresentation(task.Id, "New title", "New instructions",
			new Dictionary<Guid, string> { [step.Id] = "New step" });
		Assert.Equal("New title", task.Title);
		Assert.Equal("New instructions", task.Instructions);
		Assert.Equal("New step", step.Instruction);
		Assert.Equal(1, step.Order);
		Assert.True(step.IsRequired);
		Assert.Throws<DomainRuleViolationException>(() => experiment.ReviseTaskPresentation(task.Id, "Incomplete",
			"Missing step", new Dictionary<Guid, string>()));
	}

	/// <summary>
	/// Перевіряє сценарій «Reference_step_supports_multiple_finished_paths_and_confirmed_signature».
	/// </summary>
	[Fact]
	public void Reference_step_supports_multiple_finished_paths_and_confirmed_signature()
	{
		var executionId = Guid.NewGuid();
		var stepId = Guid.NewGuid();
		var first = ReferenceStepPath.Start(executionId, stepId, 1, Now);
		var second = ReferenceStepPath.Start(executionId, stepId, 2, Now.AddSeconds(1));
		first.Finish("[{\"action\":\"click\"}]", 1, 1250, Now.AddSeconds(2));
		second.Finish("[{\"action\":\"submit\"}]", 1, 1750, Now.AddSeconds(3));
		first.Confirm();
		second.Confirm();
		var signature = TaskStepCompletionSignature.Propose(stepId, 1, "{\"pathname\":\"/reports/created\"}", 0.9,
			Now.AddSeconds(4));
		signature.Confirm(Now.AddSeconds(5));
		Assert.Equal(ReferencePathStatus.Ready, first.Status);
		Assert.Equal(ReferencePathStatus.Ready, second.Status);
		Assert.Equal(1250, first.DurationMs);
		Assert.Equal(CompletionSignatureStatus.Confirmed, signature.Status);
	}

	/// <summary>
	/// Перевіряє сценарій «Reference_checkpoint_rejects_sensitive_raw_state_only_by_contract_boundary».
	/// </summary>
	[Fact]
	public void Reference_checkpoint_rejects_sensitive_raw_state_only_by_contract_boundary()
	{
		var checkpoint = ReferenceCheckpoint.Capture(Guid.NewGuid(), ReferenceCheckpointType.Completion, 2, Now,
			"https://example.test", "/reports/42", "title-a1b2c3d4", 1280, 720, 1.25, 0, 200,
			"{\"elements\":[{\"locatorHash\":\"e123\",\"checked\":true}]}", "{\"dialogs\":0,\"invalidControls\":0}");
		Assert.Equal("/reports/42", checkpoint.PathName);
		Assert.DoesNotContain("value", checkpoint.StructuralStateJson, StringComparison.OrdinalIgnoreCase);
		Assert.Equal("external-checkpoint-v1", checkpoint.ArtifactVersion);
	}

	/// <summary>
	/// Перевіряє сценарій «Hosted_interface_requires_key_and_forbids_external_url».
	/// </summary>
	[Fact]
	public void Hosted_interface_requires_key_and_forbids_external_url()
	{
		var experiment = Experiment.Create("Research", null, Now);
		Assert.Throws<DomainRuleViolationException>(() => experiment.AddInterface("Invalid", null,
			InterfaceDeliveryMode.Hosted, null, null, "v1", 1));
		Assert.Throws<DomainRuleViolationException>(() => experiment.AddInterface("Invalid", null,
			InterfaceDeliveryMode.Hosted, "https://example.test", "cognitive-load-demo-v1", "v1", 1));
		var hosted = experiment.AddInterface("Hosted", null, InterfaceDeliveryMode.Hosted, null,
			"cognitive-load-demo-v1", "v1", 1);
		Assert.Equal(InterfaceDeliveryMode.Hosted, hosted.DeliveryMode);
		Assert.Null(hosted.StartUrl);
		Assert.Equal("cognitive-load-demo-v1", hosted.HostedTemplateKey);
	}

	/// <summary>
	/// Перевіряє сценарій «Gaze_policy_defaults_to_disabled_and_is_immutable_after_publish».
	/// </summary>
	[Fact]
	public void Gaze_policy_defaults_to_disabled_and_is_immutable_after_publish()
	{
		var experiment = Experiment.Create("Research", null, Now);
		Assert.Equal(GazeTrackingPolicy.Disabled, experiment.GazeTrackingPolicy);
		experiment.SetGazeTrackingPolicy(GazeTrackingPolicy.Required);
		var definition = experiment.AddInterface("Hosted", null, InterfaceDeliveryMode.Hosted, null,
			"cognitive-load-demo-v1", "v1", 1);
		experiment.AddTask(definition.Id, "Task", "Do it", 1, TaskCompletionMode.ManualConfirmation);
		experiment.Publish(Now.AddMinutes(1));
		Assert.Throws<DomainRuleViolationException>(() => experiment.SetGazeTrackingPolicy(GazeTrackingPolicy.Optional));
	}

	/// <summary>
	/// Перевіряє сценарій «Post_task_assessment_policy_is_explicit_and_immutable_after_publish».
	/// </summary>
	[Fact]
	public void Post_task_assessment_policy_is_explicit_and_immutable_after_publish()
	{
		var experiment = Experiment.Create("Research", null, Now);
		Assert.Equal(PostTaskAssessmentPolicy.Disabled, experiment.PostTaskAssessmentPolicy);
		experiment.SetPostTaskAssessmentPolicy(PostTaskAssessmentPolicy.AfterEachTask);
		Assert.True(experiment.RequiresPostTaskAssessment);
		var definition = experiment.AddInterface("Hosted", null, InterfaceDeliveryMode.Hosted, null,
			"cognitive-load-demo-v1", "v1", 1);
		experiment.AddTask(definition.Id, "Task", "Do it", 1, TaskCompletionMode.ManualConfirmation);
		experiment.Publish(Now.AddMinutes(1));
		Assert.Throws<DomainRuleViolationException>(() => experiment.SetPostTaskAssessmentPolicy(PostTaskAssessmentPolicy.Disabled));
	}

	#endregion


	#region Приватні методи

	private static Experiment CreatePublishedExperiment()
	{
		var experiment = Experiment.Create("Research", null, Now);
		var experimentInterface = experiment.AddInterface("Simple UI", null, "https://example.test/simple", "v1", 1);
		experiment.AddTask(experimentInterface.Id, "Find an item", "Find and select the requested item.", 1,
			TaskCompletionMode.ManualConfirmation);
		experiment.Publish(Now.AddMinutes(1));
		return experiment;
	}

	private int GetOrder(ExperimentTaskStep x)
	{
		return x.Order;
	}

	#endregion
}
