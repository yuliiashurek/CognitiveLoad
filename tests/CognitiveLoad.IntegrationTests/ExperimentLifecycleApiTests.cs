using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CognitiveLoad.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed partial class ExperimentLifecycleApiTests(ApiFixture fixture)
{
	private readonly HttpClient _client = fixture.CreateClient();
	private class ChunkedJson : HttpContent
	{
		private readonly byte[] bytes;

		#region Публічні методи

		public ChunkedJson(string json)
		{
			bytes = Encoding.UTF8.GetBytes(json);
			Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
		}

		#endregion


		#region Захищені методи

		protected override bool TryComputeLength(out long length)
		{
			length = 0;
			return false;
		}

		protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
		{
			await stream.WriteAsync(bytes);
		}

		#endregion
	}


	#region Публічні методи

	/// <summary>
	/// Перевіряє сценарій «Application_server_does_not_allow_direct_browser_cors_requests».
	/// </summary>
	[Fact]
	public async Task Application_server_does_not_allow_direct_browser_cors_requests()
	{
		using var request = new HttpRequestMessage(HttpMethod.Options, "/api/public/access");
		request.Headers.Add("Origin", "http://localhost:5297");
		request.Headers.Add("Access-Control-Request-Method", "GET");
		request.Headers.Add("Access-Control-Request-Headers", "X-Experiment-Access-Token");
		var response = await _client.SendAsync(request);
		Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
		Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
	}

	/// <summary>
	/// Перевіряє сценарій «Invalid_requests_and_missing_resources_return_400_and_404».
	/// </summary>
	[Fact]
	public async Task Invalid_requests_and_missing_resources_return_400_and_404()
	{
		var invalid = await _client.PostAsJsonAsync("/api/admin/experiments",
			new { title = "", description = "Invalid" });
		var missing = await _client.GetAsync($"/api/admin/experiments/{Guid.NewGuid()}");
		using var accessRequest = new HttpRequestMessage(HttpMethod.Get, "/api/public/access");
		accessRequest.Headers.Add("X-Experiment-Access-Token", $"unknown-{Guid.NewGuid():N}");
		var unknownToken = await _client.SendAsync(accessRequest);
		Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
		Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
		Assert.Equal(HttpStatusCode.NotFound, unknownToken.StatusCode);
	}

	/// <summary>
	/// Перевіряє сценарій «Experiment_without_task_cannot_be_published».
	/// </summary>
	[Fact]
	public async Task Experiment_without_task_cannot_be_published()
	{
		var experiment = await CreateExperimentAsync();
		await AddInterfaceAsync(experiment.Id, 1, "Only interface");
		var response = await _client.PostAsync($"/api/admin/experiments/{experiment.Id}/publish", null);
		Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
	}

	/// <summary>
	/// Перевіряє сценарій «Step_based_external_definition_preserves_order_and_gates_participant_link_until_reference».
	/// </summary>
	[Fact]
	public async Task Step_based_external_definition_preserves_order_and_gates_participant_link_until_reference()
	{
		var experiment = await CreateExperimentAsync();
		var interfaceId = await AddInterfaceAsync(experiment.Id, 1, "Step UI");
		var taskResponse = await ReadJsonAsync(await _client.PostAsJsonAsync($"/api/admin/experiments/{experiment.Id}/interfaces/{interfaceId}/tasks",
			new { title = "Create report", instructions = "Complete every point", defaultPresentationOrder = 1,
				completionMode = 2, instructionMode = "StepByStep" }));
		var taskId = taskResponse.GetProperty("interfaces")[0].GetProperty("tasks")[0].GetProperty("id").GetGuid();
		await EnsureSuccessAsync(await _client.PostAsJsonAsync($"/api/admin/experiments/{experiment.Id}/tasks/{taskId}/steps",
			new { order = 2, instruction = "Save report", isRequired = true }));
		var configured = await ReadJsonAsync(await _client.PostAsJsonAsync($"/api/admin/experiments/{experiment.Id}/tasks/{taskId}/steps",
			new { order = 1, instruction = "Create report", isRequired = true }));
		var steps = configured.GetProperty("interfaces")[0].GetProperty("tasks")[0].GetProperty("steps")
			.EnumerateArray().ToArray();
		Assert.Equal([1, 2], steps.Select(SelectValue));
		Assert.Equal(2,
			configured.GetProperty("interfaces")[0].GetProperty("tasks")[0].GetProperty("instructionMode").GetInt32());
		await EnsureSuccessAsync(await _client.PostAsync($"/api/admin/experiments/{experiment.Id}/publish", null));
		var participant = await _client.PostAsJsonAsync($"/api/admin/experiments/{experiment.Id}/access-links",
			new { expiresAt = (DateTimeOffset? )null, isVerification = false });
		var verification = await _client.PostAsJsonAsync($"/api/admin/experiments/{experiment.Id}/access-links",
			new { expiresAt = (DateTimeOffset? )null, isVerification = true });
		Assert.Equal(HttpStatusCode.Conflict, participant.StatusCode);
		Assert.Equal(HttpStatusCode.Created, verification.StatusCode);
	}

	/// <summary>
	/// Перевіряє сценарій «Published_experiment_cannot_be_changed».
	/// </summary>
	[Fact]
	public async Task Published_experiment_cannot_be_changed()
	{
		var setup = await CreatePublishedExperimentAsync();
		var response = await _client.PostAsJsonAsync($"/api/admin/experiments/{setup.ExperimentId}/interfaces",
			InterfaceRequest(2,
			"Late interface"));
		var published = await ReadJsonAsync(await _client.GetAsync($"/api/admin/experiments/{setup.ExperimentId}"));
		var definitionId = published.GetProperty("interfaces")[0].GetProperty("id").GetGuid();
		var update = await _client.PutAsJsonAsync($"/api/admin/experiments/{setup.ExperimentId}/interfaces/{definitionId}",
			new { name = "Changed mode", deliveryMode = "Hosted", startUrl = (string? )null,
				hostedTemplateKey = "cognitive-load-demo-v1", versionLabel = "v2", defaultPresentationOrder = 1 });
		Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
		Assert.Equal(HttpStatusCode.Conflict, update.StatusCode);
	}

	/// <summary>
	/// Перевіряє сценарій «Draft_experiment_metadata_can_be_updated_but_type_is_not_part_of_the_contract».
	/// </summary>
	[Fact]
	public async Task Draft_experiment_metadata_can_be_updated_but_type_is_not_part_of_the_contract()
	{
		var experiment = await CreateExperimentAsync();
		var response = await _client.PutAsJsonAsync($"/api/admin/experiments/{experiment.Id}",
			new { title = "Updated experiment", description = "Updated description", gazeTrackingPolicy = "Optional",
				postTaskAssessmentPolicy = "AfterEachTask" });
		var updated = await ReadJsonAsync(response);
		Assert.Equal("Updated experiment", updated.GetProperty("title").GetString());
		Assert.Equal("Updated description", updated.GetProperty("description").GetString());
		Assert.Equal(2, updated.GetProperty("gazeTrackingPolicy").GetInt32());
		Assert.Equal(2, updated.GetProperty("postTaskAssessmentPolicy").GetInt32());
		Assert.False(updated.GetProperty("isPilot").GetBoolean());
	}

	/// <summary>
	/// Перевіряє сценарій «Published_experiment_metadata_remains_immutable».
	/// </summary>
	[Fact]
	public async Task Published_experiment_metadata_remains_immutable()
	{
		var experiment = await CreatePublishedExperimentAsync();
		var response = await _client.PutAsJsonAsync($"/api/admin/experiments/{experiment.ExperimentId}",
			new { title = "Should not change", description = "Should not change", gazeTrackingPolicy = "Disabled",
				postTaskAssessmentPolicy = "Disabled" });
		Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
	}

	/// <summary>
	/// Перевіряє сценарій «Closing_experiment_makes_existing_link_unavailable».
	/// </summary>
	[Fact]
	public async Task Closing_experiment_makes_existing_link_unavailable()
	{
		var setup = await CreatePublishedExperimentAsync();
		var token = await CreateAccessLinkAsync(setup.ExperimentId);
		var closed = await ReadJsonAsync(await _client.PostAsync($"/api/admin/experiments/{setup.ExperimentId}/close",
			null));
		using var accessRequest = new HttpRequestMessage(HttpMethod.Get, "/api/public/access");
		accessRequest.Headers.Add("X-Experiment-Access-Token", token);
		var access = await _client.SendAsync(accessRequest);
		Assert.Equal(3, closed.GetProperty("status").GetInt32());
		Assert.Equal(HttpStatusCode.Gone, access.StatusCode);
	}

	/// <summary>
	/// Перевіряє сценарій «Api_responses_never_expose_token_hash».
	/// </summary>
	[Fact]
	public async Task Api_responses_never_expose_token_hash()
	{
		var setup = await CreatePublishedExperimentAsync();
		var linkResponse = await _client.PostAsJsonAsync($"/api/admin/experiments/{setup.ExperimentId}/access-links",
			new { expiresAt = (DateTimeOffset? )null });
		await EnsureSuccessAsync(linkResponse);
		var linkBody = await linkResponse.Content.ReadAsStringAsync();
		using var linkDocument = JsonDocument.Parse(linkBody);
		var link = linkDocument.RootElement;
		var rawToken = link.GetProperty("rawToken").GetString()!;
		Assert.DoesNotContain("tokenHash", linkBody, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("tokenHash", await _client.GetStringAsync($"/api/admin/experiments/{setup.ExperimentId}"),
			StringComparison.OrdinalIgnoreCase);
		using var accessRequest = new HttpRequestMessage(HttpMethod.Get, "/api/public/access");
		accessRequest.Headers.Add("X-Experiment-Access-Token", rawToken);
		var publicBody = await (await _client.SendAsync(accessRequest)).Content.ReadAsStringAsync();
		Assert.DoesNotContain("tokenHash", publicBody, StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>
	/// Перевіряє сценарій «Draft_experiment_cannot_be_used_for_session».
	/// </summary>
	[Fact]
	public async Task Draft_experiment_cannot_be_used_for_session()
	{
		var setup = await CreatePublishedExperimentAsync();
		var token = await CreateAccessLinkAsync(setup.ExperimentId);
		await using (var scope = fixture.Services.CreateAsyncScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<CognitiveLoadDbContext>();
			await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE experiments SET status = 1, published_at = NULL WHERE id = {setup.ExperimentId}");
		}

		var response = await StartSessionAsync(token);
		Assert.Equal(HttpStatusCode.Gone, response.StatusCode);
	}

	/// <summary>
	/// Перевіряє сценарій «Active_link_creates_distinct_sessions_for_each_attempt».
	/// </summary>
	[Fact]
	public async Task Active_link_creates_distinct_sessions_for_each_attempt()
	{
		var setup = await CreatePublishedExperimentAsync();
		var token = await CreateAccessLinkAsync(setup.ExperimentId);
		var first = await ReadJsonAsync(await StartSessionAsync(token));
		var second = await ReadJsonAsync(await StartSessionAsync(token));
		var firstSessionId = first.GetProperty("sessionId").GetGuid();
		var secondSessionId = second.GetProperty("sessionId").GetGuid();
		Assert.NotEqual(firstSessionId, secondSessionId);
		Assert.NotEqual(first.GetProperty("anonymousCode").GetString(), second.GetProperty("anonymousCode")
			.GetString());
		await using var scope = fixture.Services.CreateAsyncScope();
		var db = scope.ServiceProvider.GetRequiredService<CognitiveLoadDbContext>();
		Assert.Equal(2, await db.Sessions.CountAsync(item => item.Id == firstSessionId || item.Id == secondSessionId));
	}

	/// <summary>
	/// Перевіряє сценарій «Expired_and_revoked_links_cannot_create_sessions».
	/// </summary>
	[Fact]
	public async Task Expired_and_revoked_links_cannot_create_sessions()
	{
		var expiredToken = $"expired-{Guid.NewGuid():N}";
		var revokedToken = $"revoked-{Guid.NewGuid():N}";
		await SeedUnavailableLinkAsync(expiredToken, revoked: false);
		await SeedUnavailableLinkAsync(revokedToken, revoked: true);
		Assert.Equal(HttpStatusCode.Gone, (await StartSessionAsync(expiredToken)).StatusCode);
		Assert.Equal(HttpStatusCode.Gone, (await StartSessionAsync(revokedToken)).StatusCode);
	}

	/// <summary>
	/// Перевіряє сценарій «Session_materializes_definitions_in_presentation_order».
	/// </summary>
	[Fact]
	public async Task Session_materializes_definitions_in_presentation_order()
	{
		var setup = await CreatePublishedExperimentAsync(twoInterfaces: true);
		var token = await CreateAccessLinkAsync(setup.ExperimentId);
		var started = await ReadJsonAsync(await StartSessionAsync(token));
		var plan = await ReadJsonAsync(await _client.GetAsync($"/api/public/sessions/{started.GetProperty("sessionId")
			.GetGuid()}"));
		var interfaces = plan.GetProperty("interfaces").EnumerateArray().ToArray();
		Assert.Equal([1, 2], interfaces.Select(SelectValue2));
		Assert.Equal(["First by design", "Second by design"], interfaces.Select(SelectValue3));
		Assert.All(interfaces, AllSession_materializes_definitions_in_presentation_order);
	}

	/// <summary>
	/// Перевіряє сценарій «Session_cannot_complete_until_executions_are_terminal».
	/// </summary>
	[Fact]
	public async Task Session_cannot_complete_until_executions_are_terminal()
	{
		var setup = await CreatePublishedExperimentAsync();
		var token = await CreateAccessLinkAsync(setup.ExperimentId);
		var started = await ReadJsonAsync(await StartSessionAsync(token));
		var sessionId = started.GetProperty("sessionId").GetGuid();
		var response = await _client.PostAsync($"/api/public/sessions/{sessionId}/complete", null);
		Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
	}

	/// <summary>
	/// Перевіряє сценарій «Abandoning_session_does_not_fail_current_interface».
	/// </summary>
	[Fact]
	public async Task Abandoning_session_does_not_fail_current_interface()
	{
		var setup = await CreatePublishedExperimentAsync();
		var token = await CreateAccessLinkAsync(setup.ExperimentId);
		var started = await ReadJsonAsync(await StartSessionAsync(token));
		var sessionId = started.GetProperty("sessionId").GetGuid();
		var plan = await ReadJsonAsync(await _client.GetAsync($"/api/public/sessions/{sessionId}"));
		var interfaceId = plan.GetProperty("interfaces")[0].GetProperty("executionId").GetGuid();
		await EnsureSuccessAsync(await _client.PostAsync($"/api/public/sessions/{sessionId}/interfaces/{interfaceId}/start",
			null));
		var abandoned = await ReadJsonAsync(await _client.PostAsync($"/api/public/sessions/{sessionId}/abandon", null));
		Assert.Equal(3, abandoned.GetProperty("status").GetInt32());
		Assert.Equal(2, abandoned.GetProperty("interfaces")[0].GetProperty("status").GetInt32());
	}

	/// <summary>
	/// Перевіряє сценарій «Full_HTTP_lifecycle_completes_session».
	/// </summary>
	[Fact]
	public async Task Full_HTTP_lifecycle_completes_session()
	{
		var setup = await CreatePublishedExperimentAsync();
		var token = await CreateAccessLinkAsync(setup.ExperimentId);
		using var accessRequest = new HttpRequestMessage(HttpMethod.Get, "/api/public/access");
		accessRequest.Headers.Add("X-Experiment-Access-Token", token);
		await EnsureSuccessAsync(await _client.SendAsync(accessRequest));
		var started = await ReadJsonAsync(await StartSessionAsync(token));
		var sessionId = started.GetProperty("sessionId").GetGuid();
		var plan = await ReadJsonAsync(await _client.GetAsync($"/api/public/sessions/{sessionId}"));
		var interfaceExecution = plan.GetProperty("interfaces")[0];
		var interfaceId = interfaceExecution.GetProperty("executionId").GetGuid();
		var taskId = interfaceExecution.GetProperty("tasks")[0].GetProperty("executionId").GetGuid();
		await EnsureSuccessAsync(await _client.PostAsync($"/api/public/sessions/{sessionId}/interfaces/{interfaceId}/start",
			null));
		await EnsureSuccessAsync(await _client.PostAsync($"/api/public/sessions/{sessionId}/interfaces/{interfaceId}/tasks/{taskId}/start",
			null));
		await EnsureSuccessAsync(await _client.PostAsync($"/api/public/sessions/{sessionId}/interfaces/{interfaceId}/tasks/{taskId}/complete",
			null));
		await EnsureSuccessAsync(await _client.PostAsync($"/api/public/sessions/{sessionId}/interfaces/{interfaceId}/complete",
			null));
		var completed = await ReadJsonAsync(await _client.PostAsync($"/api/public/sessions/{sessionId}/complete",
			null));
		Assert.Equal(2, completed.GetProperty("status").GetInt32());
	}

	/// <summary>
	/// Перевіряє сценарій «Admin_interface_api_validates_delivery_shape_and_registered_template».
	/// </summary>
	[Fact]
	public async Task Admin_interface_api_validates_delivery_shape_and_registered_template()
	{
		var templates = await ReadJsonAsync(await _client.GetAsync("/api/admin/hosted-templates"));
		Assert.Contains(templates.EnumerateArray(),
			ContainsAdmin_interface_api_validates_delivery_shape_and_registered_template);
		var experiment = await CreateExperimentAsync();
		var external = await _client.PostAsJsonAsync($"/api/admin/experiments/{experiment.Id}/interfaces",
			new { name = "External", deliveryMode = "External", startUrl = "https://example.test/path",
				hostedTemplateKey = (string? )null, versionLabel = "v1", defaultPresentationOrder = 1 });
		await EnsureSuccessAsync(external);
		var hosted = await _client.PostAsJsonAsync($"/api/admin/experiments/{experiment.Id}/interfaces",
			new { name = "Hosted", deliveryMode = "Hosted", startUrl = (string? )null,
				hostedTemplateKey = "cognitive-load-demo-v1", versionLabel = "v1", defaultPresentationOrder = 2 });
		await EnsureSuccessAsync(hosted);
		var hostedBody = await ReadJsonAsync(hosted);
		var hostedId = hostedBody.GetProperty("interfaces").EnumerateArray()
			.Single(SingleAdmin_interface_api_validates_delivery_shape_and_registered_template).GetProperty("id")
			.GetGuid();
		var updated = await _client.PutAsJsonAsync($"/api/admin/experiments/{experiment.Id}/interfaces/{hostedId}",
			new { name = "Hosted edited", deliveryMode = "Hosted", startUrl = (string? )null,
				hostedTemplateKey = "cognitive-load-demo-v1", versionLabel = "v1.1", defaultPresentationOrder = 2 });
		await EnsureSuccessAsync(updated);
		var invalidExperiment = await CreateExperimentAsync();
		var invalidPair = await _client.PostAsJsonAsync($"/api/admin/experiments/{invalidExperiment.Id}/interfaces",
			new { name = "Invalid", deliveryMode = "Hosted", startUrl = "https://example.test",
				hostedTemplateKey = "cognitive-load-demo-v1", versionLabel = "v1", defaultPresentationOrder = 1 });
		var unknownTemplate = await _client.PostAsJsonAsync($"/api/admin/experiments/{invalidExperiment.Id}/interfaces",
			new { name = "Unknown", deliveryMode = "Hosted", startUrl = (string? )null,
				hostedTemplateKey = "unknown-template", versionLabel = "v1", defaultPresentationOrder = 1 });
		Assert.Equal(HttpStatusCode.Conflict, invalidPair.StatusCode);
		Assert.Equal(HttpStatusCode.Conflict, unknownTemplate.StatusCode);
		var originMismatch = await _client.PostAsJsonAsync($"/api/admin/experiments/{invalidExperiment.Id}/interfaces",
			new { name = "Wrong origin", deliveryMode = "External", startUrl = "https://example.test/path",
				allowedOrigin = "https://different.test", hostedTemplateKey = (string? )null, versionLabel = "v1",
				defaultPresentationOrder = 1 });
		Assert.Equal(HttpStatusCode.Conflict, originMismatch.StatusCode);
	}

	/// <summary>
	/// Перевіряє сценарій «External_configuration_and_optional_assessment_are_exposed_in_session_plan».
	/// </summary>
	[Fact]
	public async Task External_configuration_and_optional_assessment_are_exposed_in_session_plan()
	{
		var experiment = await CreateExperimentAsync();
		await EnsureSuccessAsync(await _client.PutAsJsonAsync($"/api/admin/experiments/{experiment.Id}/assessment-policy",
			new { policy = "Disabled" }));
		var definitionResponse = await ReadJsonAsync(await _client.PostAsJsonAsync($"/api/admin/experiments/{experiment.Id}/interfaces",
			new { name = "External", deliveryMode = "External", startUrl = "https://example.test/catalog?ignored=1",
				allowedOrigin = "https://example.test", hostedTemplateKey = (string? )null, trackingEnabled = true,
				versionLabel = "external-v1", defaultPresentationOrder = 1 }));
		var definitionId = definitionResponse.GetProperty("interfaces")[0].GetProperty("id").GetGuid();
		await EnsureSuccessAsync(await _client.PostAsJsonAsync($"/api/admin/experiments/{experiment.Id}/interfaces/{definitionId}/tasks",
			new { title = "Choose product", instructions = "Choose and confirm", defaultPresentationOrder = 1,
				completionMode = 2, completionRuleType = "ElementClick",
				completionRuleJson = "{\"selector\":\"[data-testid='finish']\"}",
				significantActionsJson = "[{\"selector\":\"[data-testid='finish']\",\"action\":\"finish\"}]",
				errorDefinitionsJson = "[]" }));
		await EnsureSuccessAsync(await _client.PostAsync($"/api/admin/experiments/{experiment.Id}/publish", null));
		var token = await CreateAccessLinkAsync(experiment.Id);
		var started = await ReadJsonAsync(await StartSessionAsync(token));
		var plan = await ReadJsonAsync(await _client.GetAsync($"/api/public/sessions/{started.GetProperty("sessionId")
			.GetGuid()}"));
		var external = plan.GetProperty("interfaces")[0];
		var task = external.GetProperty("tasks")[0];
		Assert.False(plan.GetProperty("requiresPostTaskAssessment").GetBoolean());
		Assert.Equal("Disabled", plan.GetProperty("postTaskAssessmentPolicy").GetString());
		Assert.Equal("https://example.test", external.GetProperty("allowedOrigin").GetString());
		Assert.True(external.GetProperty("trackingEnabled").GetBoolean());
		Assert.Equal("ElementClick", task.GetProperty("completionRuleType").GetString());
		Assert.Contains("data-testid", task.GetProperty("completionRuleJson").GetString());
		Assert.Contains("finish", task.GetProperty("significantActionsJson").GetString());
	}

	/// <summary>
	/// Перевіряє сценарій «Mixed_session_plan_branches_external_and_hosted_interfaces».
	/// </summary>
	[Fact]
	public async Task Mixed_session_plan_branches_external_and_hosted_interfaces()
	{
		var experiment = await CreateExperimentAsync();
		var external = await AddInterfaceAsync(experiment.Id, 1, "External first");
		await AddTaskAsync(experiment.Id, external, 1);
		var hostedResponse = await ReadJsonAsync(await _client.PostAsJsonAsync($"/api/admin/experiments/{experiment.Id}/interfaces",
			new { name = "Hosted second", deliveryMode = "Hosted", startUrl = (string? )null,
				hostedTemplateKey = "cognitive-load-demo-v1", versionLabel = "v1", defaultPresentationOrder = 2 }));
		var hosted = hostedResponse.GetProperty("interfaces").EnumerateArray()
			.Single(SingleMixed_session_plan_branches_external_and_hosted_interfaces).GetProperty("id").GetGuid();
		await AddTaskAsync(experiment.Id, hosted, 1);
		await EnsureSuccessAsync(await _client.PostAsync($"/api/admin/experiments/{experiment.Id}/publish", null));
		var token = await CreateAccessLinkAsync(experiment.Id);
		var started = await ReadJsonAsync(await StartSessionAsync(token));
		var plan = await ReadJsonAsync(await _client.GetAsync($"/api/public/sessions/{started.GetProperty("sessionId")
			.GetGuid()}"));
		var interfaces = plan.GetProperty("interfaces").EnumerateArray().ToArray();
		Assert.Equal("External", interfaces[0].GetProperty("deliveryMode").GetString());
		Assert.Equal("https://example.test/1", interfaces[0].GetProperty("externalStartUrl").GetString());
		Assert.Equal("https://example.test", interfaces[0].GetProperty("allowedOrigin").GetString());
		Assert.True(interfaces[0].GetProperty("trackingEnabled").GetBoolean());
		Assert.Equal(JsonValueKind.Null, interfaces[0].GetProperty("hostedRunPath").ValueKind);
		Assert.Equal("Hosted", interfaces[1].GetProperty("deliveryMode").GetString());
		Assert.Equal(JsonValueKind.Null, interfaces[1].GetProperty("externalStartUrl").ValueKind);
		Assert.Equal($"/run/{interfaces[1].GetProperty("executionId").GetGuid():D}",
			interfaces[1].GetProperty("hostedRunPath").GetString());
		Assert.Equal("cognitive-load-demo-v1", interfaces[1].GetProperty("hostedTemplateKey").GetString());
	}

	/// <summary>
	/// Перевіряє сценарій «Task_completion_handles_chunked_json_with_no_content_length».
	/// </summary>
	[Theory]
	[InlineData("", HttpStatusCode.OK)]
	[InlineData("{}", HttpStatusCode.OK)]
	[InlineData("{", HttpStatusCode.BadRequest)]
	[InlineData("null", HttpStatusCode.BadRequest)]
	public async Task Task_completion_handles_chunked_json_with_no_content_length(string body, HttpStatusCode expected)
	{
		var setup = await CreatePublishedExperimentAsync();
		var started = await ReadJsonAsync(await StartSessionAsync(await CreateAccessLinkAsync(setup.ExperimentId)));
		var sessionId = started.GetProperty("sessionId").GetGuid();
		var plan = await ReadJsonAsync(await _client.GetAsync($"/api/public/sessions/{sessionId}"));
		var execution = plan.GetProperty("interfaces")[0];
		var interfaceId = execution.GetProperty("executionId").GetGuid();
		var taskId = execution.GetProperty("tasks")[0].GetProperty("executionId").GetGuid();
		await EnsureSuccessAsync(await _client.PostAsync($"/api/public/sessions/{sessionId}/interfaces/{interfaceId}/start",
			null));
		await EnsureSuccessAsync(await _client.PostAsync($"/api/public/sessions/{sessionId}/interfaces/{interfaceId}/tasks/{taskId}/start",
			null));
		using var request = new HttpRequestMessage(HttpMethod.Post,
			$"/api/public/sessions/{sessionId}/interfaces/{interfaceId}/tasks/{taskId}/complete")
		{
			Content = new ChunkedJson(body)
		};
		request.Headers.TransferEncodingChunked = true;
		using var response = await _client.SendAsync(request);
		Assert.Equal(expected, response.StatusCode);
	}

	#endregion


	#region Приватні методи

	private async Task<(Guid Id, JsonElement Json)> CreateExperimentAsync()
	{
		var json = await ReadJsonAsync(await _client.PostAsJsonAsync("/api/admin/experiments",
			new { title = $"Experiment {Guid.NewGuid():N}", description = "Integration test" }));
		return (json.GetProperty("id").GetGuid(), json);
	}

	private async Task<(Guid ExperimentId,
		Guid AccessLinkId)> CreatePublishedExperimentAsync(bool twoInterfaces = false)
	{
		var experiment = await CreateExperimentAsync();
		if (twoInterfaces)
		{
			var second = await AddInterfaceAsync(experiment.Id, 2, "Second by design");
			await AddTaskAsync(experiment.Id, second, 1);
		}

		var first = await AddInterfaceAsync(experiment.Id, 1, twoInterfaces ? "First by design" : "Interface");
		await AddTaskAsync(experiment.Id, first, 1);
		await EnsureSuccessAsync(await _client.PostAsync($"/api/admin/experiments/{experiment.Id}/publish", null));
		return (experiment.Id, Guid.Empty);
	}

	private async Task<Guid> AddInterfaceAsync(Guid experimentId, int order, string name)
	{
		var json = await ReadJsonAsync(await _client.PostAsJsonAsync($"/api/admin/experiments/{experimentId}/interfaces",
			InterfaceRequest(order,
			name)));
		return json.GetProperty("interfaces").EnumerateArray().Single(item => item.GetProperty("name")
			.GetString() == name).GetProperty("id").GetGuid();
	}

	private async Task AddTaskAsync(Guid experimentId, Guid interfaceId, int order)
	{
		await EnsureSuccessAsync(await _client.PostAsJsonAsync($"/api/admin/experiments/{experimentId}/interfaces/{interfaceId}/tasks",
			new { title = $"Task {order}", instructions = "Complete the task", defaultPresentationOrder = order,
				completionMode = 1 }));
	}

	private static object InterfaceRequest(int order, string name)
	{
		return new
		{
			name,
			description = "Test interface",
			startUrl = $"https://example.test/{order}",
			versionLabel = "v1",
			defaultPresentationOrder = order
		};
	}

	private async Task<string> CreateAccessLinkAsync(Guid experimentId)
	{
		var json = await CreateAccessLinkResponseAsync(experimentId);
		return json.GetProperty("rawToken").GetString()!;
	}

	private async Task<JsonElement> CreateAccessLinkResponseAsync(Guid experimentId)
	{
		return await ReadJsonAsync(await _client.PostAsJsonAsync($"/api/admin/experiments/{experimentId}/access-links",
			new { expiresAt = (DateTimeOffset? )null }));
	}

	private async Task<HttpResponseMessage> StartSessionAsync(string token)
	{
		using var request = new HttpRequestMessage(HttpMethod.Post, "/api/public/sessions")
		{
			Content = JsonContent.Create(new { interfacePresentationOrder = (Guid[]? )null })
		};
		request.Headers.Add("X-Experiment-Access-Token", token);
		var response = await _client.SendAsync(request);
		if (response.IsSuccessStatusCode)
		{
			var started = await response.Content.ReadFromJsonAsync<JsonElement>();
			_client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",
				started.GetProperty("sessionAccessToken").GetString());
		}

		return response;
	}

	private async Task SeedUnavailableLinkAsync(string rawToken, bool revoked)
	{
		var now = DateTimeOffset.UtcNow;
		var experiment = Experiment.Create($"Unavailable {Guid.NewGuid():N}", null, now.AddDays(-3));
		var definition = experiment.AddInterface("Interface", null, "https://example.test", "v1", 1);
		experiment.AddTask(definition.Id, "Task", "Instructions", 1, TaskCompletionMode.ManualConfirmation);
		experiment.Publish(now.AddDays(-2));
		var link = experiment.IssueAccessLink(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken)), now.AddDays(-2),
			revoked ? null : now.AddDays(-1));
		if (revoked)
		{
			link.Revoke(now.AddDays(-1));
		}

		await using var scope = fixture.Services.CreateAsyncScope();
		var db = scope.ServiceProvider.GetRequiredService<CognitiveLoadDbContext>();
		db.Experiments.Add(experiment);
		await db.SaveChangesAsync();
	}

	private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response)
	{
		await EnsureSuccessAsync(response);
		using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
		return document.RootElement.Clone();
	}

	private static async Task EnsureSuccessAsync(HttpResponseMessage response)
	{
		if (!response.IsSuccessStatusCode)
		{
			var body = await response.Content.ReadAsStringAsync();
			throw new Xunit.Sdk.XunitException($"HTTP {(int)response.StatusCode}: {body}");
		}
	}

	private int SelectValue(JsonElement x)
	{
		return x.GetProperty("order").GetInt32();
	}

	private int SelectValue2(JsonElement item)
	{
		return item.GetProperty("presentationOrder").GetInt32();
	}

	private string? SelectValue3(JsonElement item)
	{
		return item.GetProperty("name").GetString();
	}

	private void AllSession_materializes_definitions_in_presentation_order(JsonElement item)
	{
		Assert.NotEmpty(item.GetProperty("tasks").EnumerateArray());
	}

	private bool ContainsAdmin_interface_api_validates_delivery_shape_and_registered_template(JsonElement item)
	{
		return item.GetProperty("key").GetString() == "cognitive-load-demo-v1";
	}

	private bool SingleAdmin_interface_api_validates_delivery_shape_and_registered_template(JsonElement item)
	{
		return item.GetProperty("name").GetString() == "Hosted";
	}

	private bool SingleMixed_session_plan_branches_external_and_hosted_interfaces(JsonElement item)
	{
		return item.GetProperty("name").GetString() == "Hosted second";
	}

	#endregion
}
