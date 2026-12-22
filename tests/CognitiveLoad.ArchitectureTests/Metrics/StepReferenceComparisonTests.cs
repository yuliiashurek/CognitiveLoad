using System.Text.Json;
using CognitiveLoad.Application.Experiments;
using CognitiveLoad.Application.Metrics;
using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Domain.Telemetry;
using CognitiveLoad.Infrastructure.Metrics;

namespace CognitiveLoad.ArchitectureTests.Metrics;

public class StepReferenceComparisonTests
{
	private static readonly DateTimeOffset At = new(2026, 11, 1, 0, 0, 0, TimeSpan.Zero);

	#region Публічні методи

	/// <summary>
	/// Перевіряє сценарій «Longer_alternative_is_selected_by_target_sequence_not_shortest_action_count».
	/// </summary>
	[Fact]
	public void Longer_alternative_is_selected_by_target_sequence_not_shortest_action_count()
	{
		var reference = Guid.NewGuid();
		var step = Guid.NewGuid();
		var shortPath = Path(reference, step, 1, "abc", 10);
		var longPath = Path(reference, step, 2, "defgh", 20);
		var chosen = ReferencePathMatcher.Closest([shortPath, longPath], Actions("defgh"));
		Assert.Equal(longPath.Id, chosen!.Value.Path.Id);
		Assert.Equal(1, chosen.Value.Similarity);
		Assert.Equal(0, ReferencePathMatcher.Similarity(Actions("abc"), Actions("def")));
		Assert.True(ReferencePathMatcher.Similarity(Actions("abc"), Actions("acb")) < 1);
	}

	/// <summary>
	/// Перевіряє сценарій «Equal_scores_use_path_number_and_never_prefer_shorter_route».
	/// </summary>
	[Fact]
	public void Equal_scores_use_path_number_and_never_prefer_shorter_route()
	{
		var reference = Guid.NewGuid();
		var step = Guid.NewGuid();
		var first = Path(reference, step, 1, "abcd", 10);
		var second = Path(reference, step, 2, "a", 20);
		Assert.Equal(first.Id, ReferencePathMatcher.Closest([second, first], Actions("ab"))!.Value.Path.Id);
		Assert.Equal(1, ReferencePathMatcher.Similarity("[\"click\"]", "[{\"action\":\"click\"}]"));
	}

	/// <summary>
	/// Перевіряє сценарій «Unconfirmed_paths_are_not_used».
	/// </summary>
	[Fact]
	public void Unconfirmed_paths_are_not_used()
	{
		var pending = ReferenceStepPath.Start(Guid.NewGuid(), Guid.NewGuid(), 1, At);
		pending.Finish(Actions("abc"), 3, 1000, At.AddSeconds(1));
		Assert.Null(ReferencePathMatcher.Closest([pending], Actions("abc")));
	}

	/// <summary>
	/// Перевіряє сценарій «Every_step_uses_its_own_closest_path_and_matching_mouse_trajectory».
	/// </summary>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Every_step_uses_its_own_closest_path_and_matching_mouse_trajectory(bool legacy)
	{
		var experiment = Experiment.Create("Comparison", null, At);
		var definition = experiment.AddInterface("Site", null, "https://example.org", "1", 1);
		var task = experiment.AddTask(definition.Id, "Task", "Instruction", 1, TaskCompletionMode.ManualConfirmation);
		var first = experiment.AddTaskStep(task.Id, 1, "First");
		var second = experiment.AddTaskStep(task.Id, 2, "Second");
		var reference = Guid.NewGuid();
		var paths = new[]
		{
			Path(reference, first.Id, 1, "abc", 10),
			Path(reference, first.Id, 2, "defgh", 20),
			Path(reference, second.Id, 1, "ij", 30)
		};
		var referenceEvents = new List<BrowserTelemetryEvent>();
		var actualEvents = new List<BrowserTelemetryEvent>();
		long sequence = 0;
		var source = Guid.NewGuid();
		var participant = Guid.NewGuid();
		var document = Guid.NewGuid();
		foreach (var(path, time, distance)in new[]
		{
			(paths[0], 1d, .1),
			(paths[1], 14d, .3),
			(paths[2], 24d, .2)
		}

		)
		{
			AddPointer(legacy, document, ref sequence, referenceEvents, source, path.ExperimentTaskStepId,
				path.PathIndex, time, .1);
			AddPointer(legacy, document, ref sequence, referenceEvents, source, path.ExperimentTaskStepId,
				path.PathIndex, time + .1, .1 + distance);
			referenceEvents.Add(CreateEvent(document, ref sequence, source, (path.FinishedAt!.Value - At).TotalSeconds,
				"state-changed",
				new { kind = "reference-step-checkpoint", stepId = path.ExperimentTaskStepId,
					pathIndex = path.PathIndex }));
		}

		foreach (var(step, targets, time, distance)in new[]
		{
			(first, "defgh", 1d, .3),
			(second, "ij", 6d, .2)
		}

		)
		{
			AddPointer(legacy, document, ref sequence, actualEvents, participant, step.Id, 1, time, .1);
			AddPointer(legacy, document, ref sequence, actualEvents, participant, step.Id, 1, time + .1, .1 + distance);
			foreach (var target in targets)
			{
				actualEvents.Add(CreateEvent(document, ref sequence, participant, time + .2,
					"meaningful-interaction", new { stepId = step.Id, action = "button-click",
					targetKey = new string (target,
					64) }));
			}

			actualEvents.Add(CreateEvent(document, ref sequence, participant, time + 3, "state-changed",
				new { kind = "participant-step-completed", stepId = step.Id,
					semanticActions = JsonSerializer.Deserialize<JsonElement>(Actions(targets)) }));
		}

		var result = StepReferenceComparison.Calculate([first, second], paths, actualEvents, referenceEvents, At,
			At.AddSeconds(10), new MetricCalculator(), new(3,
			.1, 2000, false));
		Assert.Equal(2, result[0].PathIndex);
		Assert.Equal(1, result[1].PathIndex);
		Assert.Equal(5, result[0].ReferenceActions);
		Assert.Equal(.3, result[0].ReferenceMousePath!.Value, 10);
		Assert.Equal(.2, result[1].ReferenceMousePath!.Value, 10);
		Assert.All(result, AllEvery_step_uses_its_own_closest_path_and_matching_mouse_trajectory);
		Assert.Equal(7, result.Sum(GetReferenceActions));
		var missing = StepReferenceComparison.Calculate([first, second], paths, actualEvents, [], At,
			At.AddSeconds(10), new MetricCalculator(), new(3,
			.1, 2000, false));
		Assert.All(missing, AllEvery_step_uses_its_own_closest_path_and_matching_mouse_trajectory2);
		actualEvents.RemoveAll(RemoveAllEvery_step_uses_its_own_closest_path_and_matching_mouse_trajectory);
		var incomplete = StepReferenceComparison.Calculate([first, second], paths, actualEvents, referenceEvents, At,
			At.AddSeconds(10), new MetricCalculator(), new(3,
			.1, 2000, false));
		Assert.All(incomplete, AllEvery_step_uses_its_own_closest_path_and_matching_mouse_trajectory3);
	}

	#endregion


	#region Приватні методи

	private static string Actions(string targets)
	{
		return JsonSerializer.Serialize(targets.Select(x => new { action = "button-click", targetKey = new string (x,
			64) }));
	}

	private static ReferenceStepPath Path(Guid reference, Guid step, int index, string targets, int second)
	{
		var path = ReferenceStepPath.Start(reference, step, index, At.AddSeconds(second));
		path.Finish(Actions(targets), targets.Length, 1000, At.AddSeconds(second));
		path.Confirm();
		return path;
	}

	private BrowserTelemetryEvent CreateEvent(Guid document, ref long sequence, Guid execution, double secondAt,
		string type, object payload)
	{
		return new()
		{
			SessionTaskExecutionId = execution,
			DocumentInstanceId = document,
			SequenceNumber = ++sequence,
			ClientWallClockAt = At.AddSeconds(secondAt),
			EventType = type,
			Payload = JsonSerializer.Serialize(payload)
		};
	}

	private void AddPointer(bool legacy, Guid document, ref long sequence, List<BrowserTelemetryEvent> list,
		Guid execution, Guid step, int index, double time, double x)
	{
		var payload = new Dictionary<string, object>
		{
			["clientX"] = x * 1000,
			["clientY"] = 100,
			["normalizedX"] = x,
			["normalizedY"] = .1,
			["viewportWidth"] = 1000,
			["viewportHeight"] = 1000,
			["devicePixelRatio"] = 1
		};
		if (!legacy)
		{
			payload["stepId"] = step.ToString();
			payload["pathIndex"] = index;
		}

		list.Add(CreateEvent(document, ref sequence, execution, time, "pointer", payload));
	}

	private void AllEvery_step_uses_its_own_closest_path_and_matching_mouse_trajectory(StepReferenceMetric metric)
	{
		Assert.Equal(0, metric.InteractionOverhead);
		Assert.Equal(0, metric.RelativeMousePath!.Value, 10);
	}

	private int? GetReferenceActions(StepReferenceMetric x)
	{
		return x.ReferenceActions;
	}

	private void AllEvery_step_uses_its_own_closest_path_and_matching_mouse_trajectory2(StepReferenceMetric metric)
	{
		Assert.Null(metric.ReferenceMousePath);
		Assert.Null(metric.RelativeMousePath);
	}

	private bool RemoveAllEvery_step_uses_its_own_closest_path_and_matching_mouse_trajectory(BrowserTelemetryEvent x)
	{
		return x.EventType == "state-changed";
	}

	private void AllEvery_step_uses_its_own_closest_path_and_matching_mouse_trajectory3(StepReferenceMetric metric)
	{
		Assert.Equal("incomplete", metric.Status);
	}

	#endregion
}
