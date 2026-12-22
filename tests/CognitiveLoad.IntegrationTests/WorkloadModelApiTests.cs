using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CognitiveLoad.Infrastructure.Metrics;
using CognitiveLoad.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CognitiveLoad.IntegrationTests;

public partial class AccountApiTests
{

	#region Публічні методи

	/// <summary>
	/// Перевіряє сценарій «Model_history_is_private_to_its_administrator».
	/// </summary>
	[Fact]
	public async Task Model_history_is_private_to_its_administrator()
	{
		using var admin = fixture.CreateClient();
		var me = await admin.GetFromJsonAsync<JsonElement>("/api/account/me");
		var owner = me.GetProperty("id").GetGuid();
		var another = await Register();
		using var stranger = another.Client;
		var participant = await Register("Participant");
		using var person = participant.Client;
		var ownId = Guid.NewGuid();
		var otherId = Guid.NewGuid();
		await using (var scope = fixture.Services.CreateAsyncScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<CognitiveLoadDbContext>();
			db.AddRange(new WorkloadModelVersion { Id = ownId, AdministratorId = owner, MetricCount = 7 },
				new WorkloadModelVersion { Id = otherId, AdministratorId = another.Id, MetricCount = 7 });
			await db.SaveChangesAsync();
		}

		var own = await admin.GetFromJsonAsync<JsonElement[]>("/api/admin/workload-models");
		Assert.Contains(own!, x => x.GetProperty("id").GetGuid() == ownId);
		Assert.DoesNotContain(own!, x => x.GetProperty("id").GetGuid() == otherId);
		var other = await stranger.GetFromJsonAsync<JsonElement[]>("/api/admin/workload-models");
		Assert.Single(other!);
		Assert.Equal(otherId, other![0].GetProperty("id").GetGuid());
		Assert.Equal(HttpStatusCode.Forbidden, (await person.GetAsync("/api/admin/workload-models")).StatusCode);
	}

	#endregion
}
