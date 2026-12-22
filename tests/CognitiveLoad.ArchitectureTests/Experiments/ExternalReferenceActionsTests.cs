using CognitiveLoad.Domain.Telemetry;
using CognitiveLoad.Infrastructure.Telemetry;

namespace CognitiveLoad.ArchitectureTests.Experiments;

public class ExternalReferenceActionsTests
{
	private const string Panel = """{"viewportWidth":1920,"element":{"tag":"div","domDepth":2,"rect":{"x":1584,"y":12,"width":324,"height":508}}}""";
	private const string Work = """{"viewportWidth":1920,"element":{"tag":"div","domDepth":20,"rect":{"x":30,"y":145,"width":1885,"height":922}}}""";

	#region Публічні методи

	/// <summary>
	/// Перевіряє сценарій «Recovery_counts_custom_work_controls_but_excludes_the_legacy_panel».
	/// </summary>
	[Fact]
	public void Recovery_counts_custom_work_controls_but_excludes_the_legacy_panel()
	{
		var work = new BrowserTelemetryEvent
		{
			EventType = "click",
			Payload = Work
		};
		var panel = new BrowserTelemetryEvent
		{
			EventType = "click",
			Payload = Panel
		};
		var checkpoint = new BrowserTelemetryEvent
		{
			EventType = "state-changed",
			Payload = """{"kind":"reference-step-checkpoint"}"""
		};
		Assert.Equal(new[] { work }, ExternalReferenceActions.LegacyClicks([work, panel, checkpoint]));
		Assert.Empty(ExternalReferenceActions.LegacyClicks([work, panel]));
		Assert.Empty(ExternalReferenceActions.LegacyClicks([work, panel, checkpoint,
			new BrowserTelemetryEvent { EventType = "meaningful-interaction", Payload = "{}" }]));
	}

	/// <summary>
	/// Перевіряє сценарій «Ordinary_divs_near_the_top_are_not_mistaken_for_the_panel».
	/// </summary>
	[Fact]
	public void Ordinary_divs_near_the_top_are_not_mistaken_for_the_panel()
	{
		Assert.True(ExternalReferenceActions.IsWorkClick(Panel.Replace("1584", "100")));
		Assert.True(ExternalReferenceActions.IsWorkClick(Panel.Replace("\"domDepth\":2", "\"domDepth\":6")));
		Assert.False(ExternalReferenceActions.IsWorkClick("{}"));
	}

	#endregion
}
