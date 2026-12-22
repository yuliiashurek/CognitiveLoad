using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace CognitiveLoad.IntegrationTests;

public partial class ExperimentLifecycleApiTests
{

	#region Публічні методи

	/// <summary>
	/// Перевіряє сценарій «Reference_session_schedules_only_the_selected_variant».
	/// </summary>
	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	public async Task Reference_session_schedules_only_the_selected_variant(int selectedIndex)
	{
		var experiment = await CreateExperimentAsync();
		var first = await AddInterfaceAsync(experiment.Id, 1, "First reference variant");
		var second = await AddInterfaceAsync(experiment.Id, 2, "Second reference variant");
		await AddTaskAsync(experiment.Id, first, 1);
		await AddTaskAsync(experiment.Id, second, 1);
		await EnsureSuccessAsync(await _client.PostAsync($"/api/admin/experiments/{experiment.Id}/publish", null));
		var link = await ReadJsonAsync(await _client.PostAsJsonAsync($"/api/admin/experiments/{experiment.Id}/access-links",
			new { isVerification = true }));
		var selected = selectedIndex == 0 ? first : second;
		using var request = new HttpRequestMessage(HttpMethod.Post, "/api/public/sessions")
		{
			Content = JsonContent.Create(new { interfacePresentationOrder = new[] { selected } })
		};
		request.Headers.Add("X-Experiment-Access-Token", link.GetProperty("rawToken").GetString());
		var started = await ReadJsonAsync(await _client.SendAsync(request));
		using var planRequest = new HttpRequestMessage(HttpMethod.Get,
			$"/api/public/sessions/{started.GetProperty("sessionId").GetGuid()}");
		planRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer",
			started.GetProperty("sessionAccessToken").GetString());
		var plan = await ReadJsonAsync(await _client.SendAsync(planRequest));
		Assert.True(plan.GetProperty("isVerification").GetBoolean());
		var definition = Assert.Single(plan.GetProperty("interfaces").EnumerateArray());
		Assert.Equal(selected, definition.GetProperty("experimentInterfaceId").GetGuid());
	}

	#endregion
}
