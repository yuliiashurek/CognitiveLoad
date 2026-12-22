using System.Net.Http.Json;
using System.Text.Json;

namespace CognitiveLoad.IntegrationTests;

public partial class ExperimentLifecycleApiTests
{

	#region Публічні методи

	/// <summary>
	/// Перевіряє сценарій «Experiment_list_contains_dashboard_counts_without_loading_each_definition».
	/// </summary>
	[Fact]
	public async Task Experiment_list_contains_dashboard_counts_without_loading_each_definition()
	{
		var experiment = await CreateExperimentAsync();
		var empty = await _client.GetFromJsonAsync<JsonElement[]>("/api/admin/experiments");
		var summary = empty!.Single(x => x.GetProperty("id").GetGuid() == experiment.Id);
		Assert.Equal(0, summary.GetProperty("taskCount").GetInt32());
		Assert.Equal("-", summary.GetProperty("deliveryMode").GetString());
		var first = await AddInterfaceAsync(experiment.Id, 1, "First dashboard interface");
		var second = await AddInterfaceAsync(experiment.Id, 2, "Second dashboard interface");
		await AddTaskAsync(experiment.Id, first, 1);
		await AddTaskAsync(experiment.Id, first, 2);
		await AddTaskAsync(experiment.Id, second, 1);
		var populated = await _client.GetFromJsonAsync<JsonElement[]>("/api/admin/experiments");
		summary = populated!.Single(x => x.GetProperty("id").GetGuid() == experiment.Id);
		Assert.Equal(2, summary.GetProperty("interfaceCount").GetInt32());
		Assert.Equal(3, summary.GetProperty("taskCount").GetInt32());
		Assert.Equal("External", summary.GetProperty("deliveryMode").GetString());
	}

	#endregion
}
