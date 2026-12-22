using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using CognitiveLoad.Application.HostedInterfaces;

namespace CognitiveLoad.IntegrationTests;

[Collection(ApiCollection.Name)]
public class SurveyPilotApiTests(ApiFixture fixture)
{
	private readonly HttpClient _client = fixture.CreateClient();

	#region Публічні методи

	/// <summary>
	/// Перевіряє сценарій «Separate_confirmed_references_gate_links_and_verification_task_checks_final_state».
	/// </summary>
	[Fact]
	public async Task Separate_confirmed_references_gate_links_and_verification_task_checks_final_state()
	{
		var experiment = await Ok(await _client.PostAsJsonAsync("/api/admin/experiments",
			new { title = $"Survey {Guid.NewGuid():N}", isPilot = true }));
		var experimentId = experiment.GetProperty("id").GetGuid();
		var tasks = new Dictionary<string, Guid>();
		foreach (var(code, key, order)in new[]
		{
			("A", SurveyReferenceProtocol.VariantAKey, 1),
			("B", SurveyReferenceProtocol.VariantBKey, 2)
		}

		)
		{
			var withInterface = await Ok(await _client.PostAsJsonAsync($"/api/admin/experiments/{experimentId}/interfaces",
				new { name = $"Survey {code}", deliveryMode = "Hosted", hostedTemplateKey = key,
					versionLabel = "1.0.0", defaultPresentationOrder = order, conditionCode = code }));
			var interfaceId = withInterface.GetProperty("interfaces").EnumerateArray()
				.Single(x => x.GetProperty("conditionCode").GetString() == code).GetProperty("id").GetGuid();
			var withTask = await Ok(await _client.PostAsJsonAsync($"/api/admin/experiments/{experimentId}/interfaces/{interfaceId}/tasks",
				new { title = "Створіть анкету", instructions = "Збережіть анкету за вимогами.",
					expectedResultJson = SurveyReferenceProtocol.ExpectedFinalState, defaultPresentationOrder = 1,
					completionMode = 1, inactivityThresholdMs = 2000,
					referenceStateRouteJson = "[\"GeneralSettings\",\"QuestionsList\"]" }));
			tasks[code] = withTask.GetProperty("interfaces").EnumerateArray().Single(x => x.GetProperty("id")
				.GetGuid() == interfaceId).GetProperty("tasks")[0].GetProperty("id").GetGuid();
		}

		await Ok(await _client.PostAsync($"/api/admin/experiments/{experimentId}/publish", null));
		var linkPath = $"/api/admin/experiments/{experimentId}/access-links";
		Assert.Equal(HttpStatusCode.Conflict,
			(await _client.PostAsJsonAsync(linkPath, new { isVerification = true })).StatusCode);
		foreach (var(code, taskId)in tasks)
		{
			var referencePath = $"/api/admin/tasks/{taskId}/reference";
			var reference = await Ok(await _client.PostAsJsonAsync(referencePath,
				new { actualFinalStateJson = SurveyReferenceProtocol.ExpectedFinalState,
					significantActions = code == "A" ? new[] { "set-title", "save" } : new[] { "set-title",
					"navigate-section", "save" }, navigationStates = new[] { "GeneralSettings", "QuestionsList" },
					mouseTrajectory = new[] { new { x = 1, y = 1, normalizedX = .001, normalizedY = .001,
					viewportWidth = 1000, viewportHeight = 1000, devicePixelRatio = 1, offsetMs = 0 }, new { x = 101,
					y = 1, normalizedX = .101, normalizedY = .001, viewportWidth = 1000, viewportHeight = 1000,
					devicePixelRatio = 1, offsetMs = 100 } } }));
			Assert.Equal(SurveyReferenceProtocol.Version, reference.GetProperty("referenceProtocolVersion")
				.GetString());
			Assert.Equal("1.0.0", reference.GetProperty("interfaceVersion").GetString());
			Assert.Equal("NormalizedViewport", reference.GetProperty("mouseCoordinateSystem").GetString());
			Assert.Equal(.1, reference.GetProperty("referenceMousePathLength").GetDouble(), 10);
			Assert.Equal(100, reference.GetProperty("rawMousePathLength").GetDouble(), 10);
			Assert.Equal(1000, reference.GetProperty("viewportWidth").GetInt32());
			Assert.Equal(1000, reference.GetProperty("viewportHeight").GetInt32());
			Assert.Equal(1, reference.GetProperty("devicePixelRatio").GetDouble());
			Assert.Equal(HttpStatusCode.Conflict, (await _client.PostAsJsonAsync(linkPath,
				new { isVerification = true })).StatusCode);
			await Ok(await _client.PostAsync($"{referencePath}/{reference.GetProperty("referenceExecutionId")
				.GetGuid()}/confirm",
				null));
		}

		var link = await Ok(await _client.PostAsJsonAsync(linkPath, new { isVerification = true }));
		using var start = new HttpRequestMessage(HttpMethod.Post, "/api/public/sessions")
		{
			Content = JsonContent.Create(new { })
		};
		start.Headers.Add("X-Experiment-Access-Token", link.GetProperty("rawToken").GetString());
		var session = await Ok(await _client.SendAsync(start));
		var sessionId = session.GetProperty("sessionId").GetGuid();
		_client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
			session.GetProperty("sessionAccessToken").GetString());
		var plan = await Ok(await _client.GetAsync($"/api/public/sessions/{sessionId}"));
		Assert.True(plan.GetProperty("isVerification").GetBoolean());
		foreach (var item in plan.GetProperty("interfaces").EnumerateArray())
		{
			var executionId = item.GetProperty("executionId").GetGuid();
			var taskExecutionId = item.GetProperty("tasks")[0].GetProperty("executionId").GetGuid();
			await Ok(await _client.PostAsync($"/api/public/sessions/{sessionId}/interfaces/{executionId}/start", null));
			await Ok(await _client.PostAsync($"/api/public/sessions/{sessionId}/interfaces/{executionId}/tasks/{taskExecutionId}/start",
				null));
			var code = item.GetProperty("interfaceCondition").GetString();
			using var actual = JsonDocument.Parse(SurveyReferenceProtocol.ExpectedFinalState);
			var finalState = code == "A" ? actual.RootElement.GetRawText() : SurveyReferenceProtocol.ExpectedFinalState.Replace("\"High\"",
				"\"Normal\"");
			var completion = await Ok(await _client.PostAsJsonAsync($"/api/public/sessions/{sessionId}/interfaces/{executionId}/tasks/{taskExecutionId}/complete",
				new { finalState = JsonDocument.Parse(finalState).RootElement }));
			var validity = completion.GetProperty("interfaces").EnumerateArray()
				.Single(x => x.GetProperty("executionId").GetGuid() == executionId)
				.GetProperty("tasks")[0].GetProperty("resultValidity").GetInt32();
			Assert.Equal(code == "A" ? 1 : 2, validity);
			await Ok(await _client.PostAsync($"/api/public/sessions/{sessionId}/interfaces/{executionId}/complete",
				null));
		}

		await Ok(await _client.PostAsync($"/api/public/sessions/{sessionId}/complete", null));
		var dataset = await Ok(await _client.GetAsync($"/api/admin/experiments/{experimentId}/dataset?population=Pilot"));
		var rows = dataset.GetProperty("rows").EnumerateArray().ToArray();
		Assert.Equal(2, rows.Length);
		Assert.All(rows, AllSeparate_confirmed_references_gate_links_and_verification_task_checks_final_state);
		Assert.True(rows.Single(SingleSeparate_confirmed_references_gate_links_and_verification_task_checks_final_state)
			.GetProperty("taskSuccess").GetBoolean());
		Assert.False(rows.Single(SingleSeparate_confirmed_references_gate_links_and_verification_task_checks_final_state2)
			.GetProperty("taskSuccess").GetBoolean());
		Assert.Equal(0,
			rows.Single(SingleSeparate_confirmed_references_gate_links_and_verification_task_checks_final_state)
				.GetProperty("criticalErrorCount").GetInt32());
		Assert.Equal(1,
			rows.Single(SingleSeparate_confirmed_references_gate_links_and_verification_task_checks_final_state2)
				.GetProperty("criticalErrorCount").GetInt32());
		Assert.Equal(2,
			rows.Single(SingleSeparate_confirmed_references_gate_links_and_verification_task_checks_final_state)
				.GetProperty("referenceActionCount").GetInt32());
		Assert.Equal(3,
			rows.Single(SingleSeparate_confirmed_references_gate_links_and_verification_task_checks_final_state2)
				.GetProperty("referenceActionCount").GetInt32());
		var normalOnly = await Ok(await _client.GetAsync($"/api/admin/experiments/{experimentId}/dataset?population=Normal"));
		Assert.Empty(normalOnly.GetProperty("rows").EnumerateArray());
		var csv = await _client.GetStringAsync($"/api/admin/experiments/{experimentId}/dataset/csv?population=Verification");
		foreach (var column in new[]
		{
			"AnonymousCode",
			"IsVerification",
			"TaskResult",
			"TaskSuccess",
			"TaskCompletionTime",
			"WeightedErrorRate",
			"RevisitRate",
			"InteractionOverhead",
			"InactivityRatio",
			"RelativeMousePathLength",
			"QuadrantGazeDwellDuration",
			"RawNasaTlxScore",
			"ReferenceActionCount",
			"ReferenceMousePathLengthNormalized",
			"MouseCoordinateSystem",
			"BrowserEventCount"
		}

		)
		{
			Assert.Contains(column, csv);
		}
	}

	#endregion


	#region Приватні методи

	private static async Task<JsonElement> Ok(HttpResponseMessage response)
	{
		using (response)
		{
			Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
			var result = await response.Content.ReadFromJsonAsync<JsonElement>();
			return result.Clone();
		}
	}

	private void AllSeparate_confirmed_references_gate_links_and_verification_task_checks_final_state(JsonElement row)
	{
		Assert.True(row.GetProperty("isVerification").GetBoolean());
	}

	private bool SingleSeparate_confirmed_references_gate_links_and_verification_task_checks_final_state(JsonElement x)
	{
		return x.GetProperty("interfaceCondition").GetString() == "A";
	}

	private bool SingleSeparate_confirmed_references_gate_links_and_verification_task_checks_final_state2(JsonElement x)
	{
		return x.GetProperty("interfaceCondition").GetString() == "B";
	}

	#endregion
}
