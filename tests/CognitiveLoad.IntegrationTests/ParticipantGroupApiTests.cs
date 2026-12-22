using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CognitiveLoad.Infrastructure.Persistence;
using CognitiveLoad.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CognitiveLoad.IntegrationTests;

public sealed partial class AccountApiTests
{

	#region Публічні методи

	/// <summary>
	/// Перевіряє сценарій «Participant_groups_manage_membership_and_dynamic_experiment_access_without_cross_owner_access».
	/// </summary>
	[Fact]
	public async Task Participant_groups_manage_membership_and_dynamic_experiment_access_without_cross_owner_access()
	{
		using var admin = fixture.CreateClient();
		var me = await admin.GetFromJsonAsync<JsonElement>("/api/account/me");
		var owner = me.GetProperty("id").GetGuid();
		var first = await Register("Participant");
		var second = await Register("Participant");
		var other = await Register();
		using var firstClient = first.Client;
		using var secondClient = second.Client;
		using var otherAdmin = other.Client;
		await using (var scope = fixture.Services.CreateAsyncScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<CognitiveLoadDbContext>();
			db.AddRange(new AdministratorParticipant { AdministratorId = owner, ParticipantId = first.Id },
				new AdministratorParticipant { AdministratorId = owner, ParticipantId = second.Id });
			await db.SaveChangesAsync();
		}

		var created = await ReadSuccessfulResponseAsync(await admin.PostAsJsonAsync("/api/admin/participant-groups",
			new { name = "Пілотна група", description = "Перший набір", participantIds = new[] { first.Id,
				first.Id } }));
		var group = created.GetProperty("id").GetGuid();
		Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/admin/participant-groups",
			new { name = "пілотна група", participantIds = Array.Empty<Guid>() })).StatusCode);
		Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/admin/participant-groups",
			new { name = "Чужий учасник", participantIds = new[] { other.Id } })).StatusCode);
		Assert.Equal(HttpStatusCode.Forbidden, (await firstClient.GetAsync("/api/admin/participant-groups"))
			.StatusCode);
		Assert.Equal(HttpStatusCode.NotFound,
			(await otherAdmin.PostAsJsonAsync($"/api/admin/participant-groups/{group}",
			new { name = "Чужа зміна", participantIds = Array.Empty<Guid>() })).StatusCode);
		Assert.Equal(HttpStatusCode.NotFound,
			(await otherAdmin.PostAsJsonAsync($"/api/admin/participant-groups/{group}/remove",
			new { })).StatusCode);
		var listed = await admin.GetFromJsonAsync<JsonElement>("/api/admin/participant-groups");
		Assert.Single(listed.EnumerateArray().Single(x => x.GetProperty("id").GetGuid() == group)
			.GetProperty("participantIds").EnumerateArray());
		var experiment = (await ReadSuccessfulResponseAsync(await admin.PostAsJsonAsync("/api/admin/experiments",
			new { title = "Group assignment" }))).GetProperty("id").GetGuid();
		var definition = await ReadSuccessfulResponseAsync(await admin.PostAsJsonAsync($"/api/admin/experiments/{experiment}/interfaces",
			new { name = "Site", startUrl = "https://example.test", versionLabel = "1",
				defaultPresentationOrder = 1 }));
		var interfaceId = definition.GetProperty("interfaces")[0].GetProperty("id").GetGuid();
		await ReadSuccessfulResponseAsync(await admin.PostAsJsonAsync($"/api/admin/experiments/{experiment}/interfaces/{interfaceId}/tasks",
			new { title = "Task", instructions = "Complete", defaultPresentationOrder = 1, completionMode = 1 }));
		await ReadSuccessfulResponseAsync(await admin.PostAsync($"/api/admin/experiments/{experiment}/publish", null));
		await ReadSuccessfulResponseAsync(await admin.PostAsJsonAsync($"/api/admin/experiments/{experiment}/groups",
			new { groupIds = new[] { group } }));
		Assert.Equal(HttpStatusCode.NotFound,
			(await otherAdmin.PostAsJsonAsync($"/api/admin/experiments/{experiment}/groups",
			new { groupIds = new[] { group } })).StatusCode);
		Assert.True(await HasExperimentAsync(experiment, firstClient));
		Assert.False(await HasExperimentAsync(experiment, secondClient));
		await ReadSuccessfulResponseAsync(await admin.PostAsJsonAsync($"/api/admin/participant-groups/{group}",
			new { name = "Оновлена група", participantIds = new[] { second.Id } }));
		Assert.False(await HasExperimentAsync(experiment, firstClient));
		Assert.True(await HasExperimentAsync(experiment, secondClient));
		Assert.Equal(HttpStatusCode.NotFound,
			(await firstClient.PostAsJsonAsync($"/api/account/experiments/{experiment}/enter",
			new { })).StatusCode);
		var entry = await ReadSuccessfulResponseAsync(await secondClient.PostAsJsonAsync($"/api/account/experiments/{experiment}/enter",
			new { }));
		var token = entry.GetProperty("accessToken").GetString();
		await ReadSuccessfulResponseAsync(await StartSecondSessionAsync(token, secondClient));
		var audience = await admin.GetFromJsonAsync<JsonElement>($"/api/admin/experiments/{experiment}/participants");
		Assert.Contains(audience.EnumerateArray(), x => x.GetProperty("email").GetString() == second.Email);
		await ReadSuccessfulResponseAsync(await admin.PostAsJsonAsync($"/api/admin/participants/{second.Id}/remove",
			new { }));
		Assert.False(await HasExperimentAsync(experiment, secondClient));
		Assert.Equal(HttpStatusCode.Forbidden, (await StartSecondSessionAsync(token, secondClient)).StatusCode);
		listed = await admin.GetFromJsonAsync<JsonElement>("/api/admin/participant-groups");
		Assert.Empty(listed.EnumerateArray().Single(x => x.GetProperty("id").GetGuid() == group)
			.GetProperty("participantIds").EnumerateArray());
		await ReadSuccessfulResponseAsync(await admin.PostAsJsonAsync($"/api/admin/participant-groups/{group}",
			new { name = "Оновлена група", participantIds = new[] { first.Id } }));
		var temporaryExperiment = (await ReadSuccessfulResponseAsync(await admin.PostAsJsonAsync("/api/admin/experiments",
			new { title = "Delete assigned experiment" }))).GetProperty("id").GetGuid();
		await ReadSuccessfulResponseAsync(await admin.PostAsJsonAsync($"/api/admin/experiments/{temporaryExperiment}/groups",
			new { groupIds = new[] { group } }));
		Assert.True((await admin.DeleteAsync($"/api/admin/experiments/{temporaryExperiment}")).IsSuccessStatusCode);
		await ReadSuccessfulResponseAsync(await admin.PostAsJsonAsync($"/api/admin/participant-groups/{group}/remove",
			new { }));
		await using var finalScope = fixture.Services.CreateAsyncScope();
		var finalDb = finalScope.ServiceProvider.GetRequiredService<CognitiveLoadDbContext>();
		Assert.False(await finalDb.Set<ExperimentGroupAssignment>().AnyAsync(x => x.GroupId == group));
		Assert.False(await finalDb.Set<ParticipantGroupMember>().AnyAsync(x => x.GroupId == group));
		Assert.True(await finalDb.Users.AnyAsync(x => x.Id == second.Id));
		Assert.False(await finalDb.Set<ExperimentAssignment>().AnyAsync(x => x.ExperimentId == experiment));
	}

	#endregion


	#region Приватні методи

	private async Task<JsonElement> ReadSuccessfulResponseAsync(HttpResponseMessage response)
	{
		Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
		return await response.Content.ReadFromJsonAsync<JsonElement>();
	}

	private async Task<bool> HasExperimentAsync(Guid experiment, HttpClient client)
	{
		var items = await client.GetFromJsonAsync<JsonElement>("/api/account/experiments");
		return items.EnumerateArray().Any(x => x.GetProperty("id").GetGuid() == experiment && x.GetProperty("mine")
			.GetBoolean());
	}

	private async Task<HttpResponseMessage> StartSecondSessionAsync(string? token, HttpClient secondClient)
	{
		using var request = new HttpRequestMessage(HttpMethod.Post, "/api/public/sessions")
		{
			Content = JsonContent.Create(new { })
		};
		request.Headers.Add("X-Experiment-Access-Token", token);
		return await secondClient.SendAsync(request);
	}

	#endregion
}
