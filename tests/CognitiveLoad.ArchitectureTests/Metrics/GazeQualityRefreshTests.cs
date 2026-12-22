using System.Text.Json;
using CognitiveLoad.Application.Metrics;
using CognitiveLoad.Domain.Metrics;
using CognitiveLoad.Infrastructure.Metrics;

namespace CognitiveLoad.ArchitectureTests.Metrics;

public sealed class GazeQualityRefreshTests
{

	#region Публічні методи

	/// <summary>
	/// Перевіряє сценарій «Reassessment_changes_only_gaze_quality_and_retains_reference_and_measurement_values».
	/// </summary>
	[Fact]
	public void Reassessment_changes_only_gaze_quality_and_retains_reference_and_measurement_values()
	{
		var reference = Guid.NewGuid();
		var metric = new TaskMetricResult
		{
			TaskCompletionTimeMs = 12345,
			QuadrantGazeDwellMeanMs = 456,
			InputsJson = JsonSerializer.Serialize(new { ContextPolicyVersion = 11, ReferenceExecutionId = reference,
				ReferenceActiveTimeMs = 5000, GazeQualityPolicy = "capture-quality-v1",
				GazeEligibleForAnalysis = false, RevisitEligibleForAnalysis = false }),
			QualityFlags = (long)(MetricQualityFlag.LowGazeCoverage | MetricQualityFlag.IncompleteScreenObservation | MetricQualityFlag.DiscontinuousGazeData)
		};
		var assessment = GazeQualityRefresh.Evaluate(metric.InputsJson, metric.QualityFlags, new CaptureQuality(.6, 210,
			true) { UsableSamples = 100, MaximumObservedGapMs = 4000 }, true);
		var flags = (MetricQualityFlag)assessment.QualityFlags;
		Assert.False(flags.HasFlag(MetricQualityFlag.LowGazeCoverage));
		Assert.True(flags.HasFlag(MetricQualityFlag.PartialGazeCoverage));
		Assert.True(flags.HasFlag(MetricQualityFlag.IncompleteScreenObservation));
		Assert.True(flags.HasFlag(MetricQualityFlag.DiscontinuousGazeData));
		Assert.Equal(12345, metric.TaskCompletionTimeMs);
		Assert.Equal(456, metric.QuadrantGazeDwellMeanMs);
		using var document = JsonDocument.Parse(assessment.InputsJson);
		var inputs = document.RootElement;
		Assert.Equal(reference, inputs.GetProperty("ReferenceExecutionId").GetGuid());
		Assert.Equal(5000, inputs.GetProperty("ReferenceActiveTimeMs").GetInt32());
		Assert.False(inputs.GetProperty("RevisitEligibleForAnalysis").GetBoolean());
		Assert.True(inputs.GetProperty("GazeEligibleForAnalysis").GetBoolean());
		Assert.Equal("limited", inputs.GetProperty("GazeCoverageLevel").GetString());
		Assert.Equal(CaptureQuality.PolicyVersion, inputs.GetProperty("GazeQualityPolicy").GetString());
		var rejected = GazeQualityRefresh.Evaluate(assessment.InputsJson, assessment.QualityFlags,
			new CaptureQuality(.35,
			210, false), true);
		Assert.True(((MetricQualityFlag)rejected.QualityFlags).HasFlag(MetricQualityFlag.LowGazeCoverage));
		Assert.False(((MetricQualityFlag)rejected.QualityFlags).HasFlag(MetricQualityFlag.PartialGazeCoverage));
	}

	#endregion
}
