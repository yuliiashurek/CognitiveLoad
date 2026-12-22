using Microsoft.AspNetCore.DataProtection;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using CognitiveLoad.Infrastructure.Persistence;
using CognitiveLoad.Infrastructure.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CognitiveLoad.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed partial class AccountApiTests(ApiFixture fixture)
{
	const string Password = "Strong-password-123!";
	TestAccountMail Mail => (TestAccountMail)fixture.Services.GetRequiredService<IAccountMail>();


	#region Публічні методи

	/// <summary>
	/// Перевіряє сценарій «Experiment_audience_filters_enforce_catalog_and_entry_and_invitation_assigns_existing_account».
	/// </summary>
	[Fact]
	public async Task Experiment_audience_filters_enforce_catalog_and_entry_and_invitation_assigns_existing_account()
	{
		using var admin = fixture.CreateClient();
		var p = await Register("Participant");
		using var participant = p.Client;
		var created = await admin.PostAsJsonAsync("/api/admin/experiments", new { title = "Audience access test" });
		var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
		var definition = await admin.PostAsJsonAsync($"/api/admin/experiments/{id}/interfaces",
			new { name = "External", startUrl = "https://example.test/", versionLabel = "v1",
				defaultPresentationOrder = 1 });
		var iface = (await definition.Content.ReadFromJsonAsync<JsonElement>())
			.GetProperty("interfaces")[0].GetProperty("id").GetGuid();
		Assert.True((await admin.PostAsJsonAsync($"/api/admin/experiments/{id}/interfaces/{iface}/tasks",
			new { title = "Task", instructions = "Complete", defaultPresentationOrder = 1, completionMode = 1 }))
				.IsSuccessStatusCode);
		Assert.True((await admin.PostAsync($"/api/admin/experiments/{id}/publish", null)).IsSuccessStatusCode);
		Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"/api/admin/experiments/{id}/audience",
			new { isPublic = true, filters = new { minimumAge = 60, maximumAge = 20 } })).StatusCode);
		Assert.True((await admin.PostAsJsonAsync($"/api/admin/experiments/{id}/audience",
			new { isPublic = true, filters = new { minimumAge = 40, maximumAge = 70 } })).IsSuccessStatusCode);
		Assert.DoesNotContain((await participant.GetFromJsonAsync<JsonElement[]>("/api/account/experiments"))!,
			x => x.GetProperty("id").GetGuid() == id);
		Assert.Equal(HttpStatusCode.NotFound, (await participant.PostAsJsonAsync($"/api/account/experiments/{id}/enter",
			new { })).StatusCode);
		var other = await Register();
		using (other.Client)
		{
			Assert.Equal(HttpStatusCode.NotFound,
				(await other.Client.GetAsync($"/api/admin/experiments/{id}/audience")).StatusCode);
		}

		Assert.True((await admin.PostAsJsonAsync("/api/admin/participants/invite",
			new { email = p.Email, experimentId = id })).IsSuccessStatusCode);
		Assert.Contains((await participant.GetFromJsonAsync<JsonElement[]>("/api/account/experiments"))!,
			x => x.GetProperty("id").GetGuid() == id && x.GetProperty("mine").GetBoolean());
		Assert.True((await participant.PostAsJsonAsync($"/api/account/experiments/{id}/enter", new { }))
			.IsSuccessStatusCode);
		Assert.DoesNotContain("href=", Mail.Messages.Last(x => x.Email.Equals(p.Email,
			StringComparison.OrdinalIgnoreCase)).Body);
		var rows = await admin.GetFromJsonAsync<JsonElement[]>($"/api/admin/experiments/{id}/participants");
		Assert.Contains(rows!, x => x.GetProperty("email").GetString()!.Equals(p.Email,
			StringComparison.OrdinalIgnoreCase));
		var fresh = Guid.NewGuid() + "@test.local";
		Assert.True((await admin.PostAsJsonAsync("/api/admin/participants/invite",
			new { email = fresh, experimentId = id })).IsSuccessStatusCode);
		Assert.Contains("href=",
			Mail.Messages.Last(x => x.Email.Equals(fresh, StringComparison.OrdinalIgnoreCase)).Body);
		rows = await admin.GetFromJsonAsync<JsonElement[]>($"/api/admin/experiments/{id}/participants");
		Assert.Contains(rows!, x => x.GetProperty("email").GetString()!.Equals(fresh,
			StringComparison.OrdinalIgnoreCase));
	}

	/// <summary>
	/// Перевіряє сценарій «Registration_requires_confirmation_and_creates_one_identity».
	/// </summary>
	[Theory]
	[InlineData("Administrator")]
	[InlineData("Participant")]
	public async Task Registration_requires_confirmation_and_creates_one_identity(string role)
	{
		using var c = await Anonymous();
		var email = Guid.NewGuid() + "@test.local";
		Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync("/api/account/register",
			new { email, name = "Ім’я", role, profile = Profile() })).StatusCode);
		Assert.Equal(HttpStatusCode.Unauthorized, (await c.PostAsJsonAsync("/api/account/login",
			new { email, password = Password })).StatusCode);
		var link = Link(email);
		var complete = new
		{
			id = link.Id,
			token = link.Token,
			password = Password
		};
		Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync("/api/account/complete", complete)).StatusCode);
		Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/account/complete", complete))
			.StatusCode);
		Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync("/api/account/register",
			new { email = email.ToUpperInvariant(), name = "Інше", role, profile = Profile() })).StatusCode);
		using var scope = fixture.Services.CreateScope();
		var db = scope.ServiceProvider.GetRequiredService<CognitiveLoadDbContext>();
		Assert.Equal(1, await db.Users.CountAsync(x => x.NormalizedEmail == email.ToUpperInvariant()));
	}

	/// <summary>
	/// Перевіряє сценарій «Role_and_mode_changes_do_not_create_another_account_or_grant_permissions».
	/// </summary>
	[Fact]
	public async Task Role_and_mode_changes_do_not_create_another_account_or_grant_permissions()
	{
		var(c, email, id) = await Register("Participant");
		using (c)
		{
			Assert.Equal(HttpStatusCode.Forbidden, (await c.PostAsJsonAsync("/api/account/mode",
				new { role = "Administrator" })).StatusCode);
			Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/admin/experiments")).StatusCode);
			Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync("/api/account/role",
				new { role = "Administrator" })).StatusCode);
			await ApiFixture.PrepareCsrfAsync(c);
			Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync("/api/account/mode",
				new { role = "Administrator" })).StatusCode);
			var me = await c.GetFromJsonAsync<JsonElement>("/api/account/me");
			Assert.Equal(id, me.GetProperty("id").GetGuid());
			Assert.Equal(2, me.GetProperty("roles").GetArrayLength());
			Assert.Equal("Administrator", me.GetProperty("lastMode").GetString());
		}
	}

	/// <summary>
	/// Перевіряє сценарій «Invitation_GET_does_not_consume_and_acceptance_is_idempotent».
	/// </summary>
	[Fact]
	public async Task Invitation_GET_does_not_consume_and_acceptance_is_idempotent()
	{
		using var admin = fixture.CreateClient();
		var email = Guid.NewGuid() + "@test.local";
		Assert.Equal(HttpStatusCode.OK,
			(await admin.PostAsJsonAsync("/api/admin/participants/invite", new { email })).StatusCode);
		var link = Link(email);
		using var c = await Anonymous();
		for (var n = 0; n < 2; n++)
		{
			Assert.Equal(HttpStatusCode.OK,
				(await c.GetAsync($"/api/invitations/{link.Id}?token={Uri.EscapeDataString(link.Token)}")).StatusCode);
		}

		using (var scope = fixture.Services.CreateScope())
		{
			Assert.Equal("Pending",
				(await scope.ServiceProvider.GetRequiredService<CognitiveLoadDbContext>().Set<Invitation>()
					.FindAsync(link.Id))!.Status);
		}

		var input = new
		{
			token = link.Token,
			name = "Учасник",
			password = Password,
			profile = Profile()
		};
		Assert.Equal(HttpStatusCode.OK,
			(await c.PostAsJsonAsync($"/api/invitations/{link.Id}/accept", input)).StatusCode);
		Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync("/api/account/login",
			new { email, password = Password })).StatusCode);
		await ApiFixture.PrepareCsrfAsync(c);
		Assert.Equal(HttpStatusCode.OK,
			(await c.PostAsJsonAsync($"/api/invitations/{link.Id}/accept", input)).StatusCode);
		using var s = fixture.Services.CreateScope();
		var db = s.ServiceProvider.GetRequiredService<CognitiveLoadDbContext>();
		var invitation = (await db.Set<Invitation>().FindAsync(link.Id))!;
		Assert.Equal(1,
			await db.Set<AdministratorParticipant>()
				.CountAsync(x => x.AdministratorId == invitation.AdministratorId
				&& x.ParticipantId == invitation.RecipientId));
	}

	/// <summary>
	/// Перевіряє сценарій «Existing_account_accepts_without_replacing_password».
	/// </summary>
	[Theory]
	[InlineData("Participant")]
	[InlineData("Administrator")]
	public async Task Existing_account_accepts_without_replacing_password(string role)
	{
		var(c, email, id) = await Register(role);
		using (c)
		{
			using var admin = fixture.CreateClient();
			await admin.PostAsJsonAsync("/api/admin/participants/invite", new { email });
			var link = Link(email);
			using var wrong = fixture.CreateClient();
			Assert.Equal(HttpStatusCode.Conflict, (await wrong.PostAsJsonAsync($"/api/invitations/{link.Id}/accept",
				new { token = link.Token, profile = Profile() })).StatusCode);
			Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync($"/api/invitations/{link.Id}/accept",
				new { token = link.Token, profile = Profile() })).StatusCode);
			await ApiFixture.PrepareCsrfAsync(c);
			using var s = fixture.Services.CreateScope();
			Assert.True(await s.ServiceProvider.GetRequiredService<UserManager<Account>>()
				.CheckPasswordAsync((await s.ServiceProvider.GetRequiredService<CognitiveLoadDbContext>()
				.Users.FindAsync(id))!,
				Password));
		}
	}

	/// <summary>
	/// Перевіряє сценарій «Cancel_resend_and_expiry_invalidate_invitation_links».
	/// </summary>
	[Fact]
	public async Task Cancel_resend_and_expiry_invalidate_invitation_links()
	{
		using var admin = fixture.CreateClient();
		var email = Guid.NewGuid() + "@test.local";
		await admin.PostAsJsonAsync("/api/admin/participants/invite", new { email });
		var old = Link(email);
		Assert.Equal(HttpStatusCode.TooManyRequests,
			(await admin.PostAsJsonAsync($"/api/admin/participants/{old.Id}/resend",
			new { })).StatusCode);
		using (var s = fixture.Services.CreateScope())
		{
			var db = s.ServiceProvider.GetRequiredService<CognitiveLoadDbContext>();
			var i = (await db.Set<Invitation>().FindAsync(old.Id))!;
			i.SentAt = DateTimeOffset.UtcNow.AddMinutes(-2);
			await db.SaveChangesAsync();
		}

		Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/admin/participants/{old.Id}/resend",
			new { })).StatusCode);
		var current = Link(email);
		using var anon = await Anonymous();
		Assert.Equal(HttpStatusCode.BadRequest,
			(await anon.GetAsync($"/api/invitations/{old.Id}?token={Uri.EscapeDataString(old.Token)}")).StatusCode);
		using (var s = fixture.Services.CreateScope())
		{
			var db = s.ServiceProvider.GetRequiredService<CognitiveLoadDbContext>();
			var i = (await db.Set<Invitation>().FindAsync(old.Id))!;
			i.ExpiresAt = DateTimeOffset.UtcNow.AddSeconds(-1);
			await db.SaveChangesAsync();
		}

		Assert.Equal(HttpStatusCode.BadRequest, (await anon.PostAsJsonAsync($"/api/invitations/{old.Id}/accept",
			new { token = current.Token })).StatusCode);
		await admin.PostAsJsonAsync($"/api/admin/participants/{old.Id}/cancel", new { });
		Assert.Equal(HttpStatusCode.BadRequest,
			(await anon.GetAsync($"/api/invitations/{old.Id}?token={Uri.EscapeDataString(current.Token)}")).StatusCode);
	}

	/// <summary>
	/// Перевіряє сценарій «Password_reset_is_single_use_purpose_bound_and_revokes_old_session».
	/// </summary>
	[Fact]
	public async Task Password_reset_is_single_use_purpose_bound_and_revokes_old_session()
	{
		var(c, email, id) = await Register();
		using (c)
		{
			using var anon = await Anonymous();
			using (var s = fixture.Services.CreateScope())
			{
				var db = s.ServiceProvider.GetRequiredService<CognitiveLoadDbContext>();
				var u = (await db.Users.FindAsync(id))!;
				u.LastMailAt = DateTimeOffset.UtcNow.AddMinutes(-2);
				await db.SaveChangesAsync();
			}

			Assert.Equal(HttpStatusCode.OK,
				(await anon.PostAsJsonAsync("/api/account/forgot", new { email })).StatusCode);
			var link = Link(email);
			var reset = new
			{
				id,
				token = link.Token,
				password = "Changed-password-456!"
			};
			Assert.Equal(HttpStatusCode.BadRequest,
				(await anon.PostAsJsonAsync("/api/account/complete", reset)).StatusCode);
			Assert.Equal(HttpStatusCode.OK, (await anon.PostAsJsonAsync("/api/account/reset", reset)).StatusCode);
			Assert.Equal(HttpStatusCode.BadRequest,
				(await anon.PostAsJsonAsync("/api/account/reset", reset)).StatusCode);
			Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync("/api/account/me")).StatusCode);
		}
	}

	/// <summary>
	/// Перевіряє сценарій «Csrf_is_required_and_foreign_experiments_are_hidden».
	/// </summary>
	[Fact]
	public async Task Csrf_is_required_and_foreign_experiments_are_hidden()
	{
		using var anon = fixture.CreateAnonymousClient();
		Assert.Equal(HttpStatusCode.BadRequest, (await anon.PostAsJsonAsync("/api/account/register",
			new { email = "x@test.local" })).StatusCode);
		Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/admin/experiments")).StatusCode);
		Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/API/ADMIN/EXPERIMENTS")).StatusCode);
		using var admin = fixture.CreateClient();
		var create = await admin.PostAsJsonAsync("/api/admin/experiments", new { title = "Приватний експеримент" });
		Assert.True(create.IsSuccessStatusCode, await create.Content.ReadAsStringAsync());
		var experiment = await create.Content.ReadFromJsonAsync<JsonElement>();
		var id = experiment.GetProperty("id").GetGuid();
		var(other, _, _) = await Register();
		using (other)
		{
			Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync("/api/admin/experiments/" + id)).StatusCode);
			Assert.Equal(HttpStatusCode.NotFound,
				(await other.GetAsync($"/api/admin/experiments/{id}/dataset")).StatusCode);
			Assert.Empty((await other.GetFromJsonAsync<JsonElement[]>("/api/admin/experiments"))!);
		}
	}

	/// <summary>
	/// Перевіряє сценарій «Expired_confirmation_and_invalid_profile_are_rejected».
	/// </summary>
	[Fact]
	public async Task Expired_confirmation_and_invalid_profile_are_rejected()
	{
		using var c = await Anonymous();
		var email = Guid.NewGuid() + "@test.local";
		Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/account/register",
			new { email, name = "Тест", role = "Participant", profile = new { age = 10, activity = "invalid" } }))
				.StatusCode);
		await c.PostAsJsonAsync("/api/account/register", new { email, name = "Тест", role = "Administrator" });
		var link = Link(email);
		var options = fixture.Services.GetRequiredService<IOptions<DataProtectionTokenProviderOptions>>().Value;
		var original = options.TokenLifespan;
		try
		{
			options.TokenLifespan = TimeSpan.FromSeconds(-1);
			Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/account/complete",
				new { id = link.Id, token = link.Token, password = Password })).StatusCode);
		}
		finally
		{
			options.TokenLifespan = original;
		}
	}

	/// <summary>
	/// Перевіряє сценарій «Lockout_password_change_and_logout_revoke_sessions».
	/// </summary>
	[Fact]
	public async Task Lockout_password_change_and_logout_revoke_sessions()
	{
		var(c, email, id) = await Register();
		using (c)
		{
			using var anon = await Anonymous();
			for (var n = 0; n < 5; n++)
			{
				Assert.Equal(HttpStatusCode.Unauthorized, (await anon.PostAsJsonAsync("/api/account/login",
					new { email, password = "incorrect" })).StatusCode);
			}

			Assert.Equal(HttpStatusCode.Unauthorized, (await anon.PostAsJsonAsync("/api/account/login",
				new { email, password = Password })).StatusCode);
			using (var s = fixture.Services.CreateScope())
			{
				var users = s.ServiceProvider.GetRequiredService<UserManager<Account>>();
				var u = (await users.FindByIdAsync(id.ToString()))!;
				Assert.True(await users.IsLockedOutAsync(u));
				await users.SetLockoutEndDateAsync(u, DateTimeOffset.UtcNow.AddMinutes(-1));
			}

			Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/account/password",
				new { currentPassword = "incorrect", password = "Changed-password-123!" })).StatusCode);
			Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync("/api/account/password",
				new { currentPassword = Password, password = "Changed-password-123!" })).StatusCode);
			await ApiFixture.PrepareCsrfAsync(c);
			Assert.Equal(HttpStatusCode.Unauthorized, (await anon.PostAsJsonAsync("/api/account/login",
				new { email, password = Password })).StatusCode);
			Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync("/api/account/logout", new { })).StatusCode);
			Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync("/api/account/me")).StatusCode);
		}
	}

	/// <summary>
	/// Перевіряє сценарій «Pending_registration_also_receives_invitation_notification_without_another_signup_link».
	/// </summary>
	[Fact]
	public async Task Pending_registration_also_receives_invitation_notification_without_another_signup_link()
	{
		using var c = await Anonymous();
		using var admin = fixture.CreateClient();
		var email = Guid.NewGuid() + "@test.local";
		Assert.True((await c.PostAsJsonAsync("/api/account/register",
			new { email, firstName = "Олена", lastName = "Коваль", role = "Administrator" })).IsSuccessStatusCode);
		var confirmation = Link(email);
		Assert.True((await admin.PostAsJsonAsync("/api/admin/participants/invite", new { email })).IsSuccessStatusCode);
		Assert.DoesNotContain("href=",
			Mail.Messages.Last(x => x.Email.Equals(email, StringComparison.OrdinalIgnoreCase)).Body);
		Assert.True((await c.PostAsJsonAsync("/api/account/complete",
			new { id = confirmation.Id, token = confirmation.Token, password = Password })).IsSuccessStatusCode);
		Assert.True((await c.PostAsJsonAsync("/api/account/login", new { email, password = Password }))
			.IsSuccessStatusCode);
		Assert.Single((await c.GetFromJsonAsync<JsonElement[]>("/api/account/invitations"))!);
	}

	/// <summary>
	/// Перевіряє сценарій «Existing_recipient_gets_notification_without_links_and_accepts_in_their_own_cabinet».
	/// </summary>
	[Fact]
	public async Task Existing_recipient_gets_notification_without_links_and_accepts_in_their_own_cabinet()
	{
		var participant = await Register("Participant");
		using var c = participant.Client;
		using var admin = fixture.CreateClient();
		Assert.True((await admin.PostAsJsonAsync("/api/admin/participants/invite",
			new { email = participant.Email })).IsSuccessStatusCode);
		var body = Mail.Messages.Last(x => x.Email.Equals(participant.Email, StringComparison.OrdinalIgnoreCase)).Body;
		Assert.DoesNotContain("href=", body);
		Assert.DoesNotContain("https://", body);
		var inbox = await c.GetFromJsonAsync<JsonElement[]>("/api/account/invitations");
		Assert.Single(inbox!);
		var id = inbox![0].GetProperty("id").GetGuid();
		var another = await Register("Participant");
		using var wrong = another.Client;
		Assert.Equal(HttpStatusCode.NotFound, (await wrong.PostAsJsonAsync($"/api/account/invitations/{id}/accept",
			new { })).StatusCode);
		Assert.True((await c.PostAsJsonAsync($"/api/account/invitations/{id}/accept", new { })).IsSuccessStatusCode);
		Assert.True((await c.PostAsJsonAsync($"/api/account/invitations/{id}/accept", new { })).IsSuccessStatusCode);
		Assert.Empty((await c.GetFromJsonAsync<JsonElement[]>("/api/account/invitations"))!);
	}

	/// <summary>
	/// Перевіряє сценарій «New_invitee_creates_password_first_and_must_complete_profile_before_experiments».
	/// </summary>
	[Fact]
	public async Task New_invitee_creates_password_first_and_must_complete_profile_before_experiments()
	{
		using var admin = fixture.CreateClient();
		var email = Guid.NewGuid() + "@test.local";
		Assert.True((await admin.PostAsJsonAsync("/api/admin/participants/invite", new { email })).IsSuccessStatusCode);
		var link = Link(email);
		using var c = await Anonymous();
		Assert.True((await c.PostAsJsonAsync($"/api/invitations/{link.Id}/accept",
			new { token = link.Token, password = Password })).IsSuccessStatusCode);
		Assert.True((await c.PostAsJsonAsync("/api/account/login", new { email, password = Password }))
			.IsSuccessStatusCode);
		await ApiFixture.PrepareCsrfAsync(c);
		var me = await c.GetFromJsonAsync<JsonElement>("/api/account/me");
		Assert.Equal(JsonValueKind.Null, me.GetProperty("profile").ValueKind);
		Assert.True(me.GetProperty("requiresProfileCompletion").GetBoolean());
		foreach (var path in new[]
		{
			"/api/account/experiments",
			"/api/account/invitations",
			"/api/admin/participants/all"
		}

		)
		{
			Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync(path)).StatusCode);
		}

		Assert.Equal(HttpStatusCode.Forbidden, (await c.PostAsJsonAsync("/api/account/role",
			new { role = "Administrator" })).StatusCode);
		Assert.Equal(HttpStatusCode.Forbidden, (await c.PostAsJsonAsync("/api/account/mode",
			new { role = "Participant" })).StatusCode);
		Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/account/profile",
			new { firstName = "Новий", lastName = "Користувач", profile = new { age = 10, activity = "it" } }))
				.StatusCode);
		Assert.True((await c.PostAsJsonAsync("/api/account/profile",
			new { firstName = "Новий", lastName = "Користувач", profile = Profile() })).IsSuccessStatusCode);
		me = await c.GetFromJsonAsync<JsonElement>("/api/account/me");
		Assert.Equal(29, me.GetProperty("profile").GetProperty("age").GetInt32());
		Assert.False(me.GetProperty("requiresProfileCompletion").GetBoolean());
		Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/api/account/experiments")).StatusCode);
	}

	/// <summary>
	/// Перевіряє сценарій «Account_deletion_requires_password_revokes_sessions_and_frees_email».
	/// </summary>
	[Fact]
	public async Task Account_deletion_requires_password_revokes_sessions_and_frees_email()
	{
		var account = await Register();
		using var c = account.Client;
		Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/account/delete",
			new { currentPassword = "wrong" })).StatusCode);
		Assert.True((await c.PostAsJsonAsync("/api/account/delete", new { currentPassword = Password }))
			.IsSuccessStatusCode);
		Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync("/api/account/me")).StatusCode);
		using var anon = await Anonymous();
		Assert.Equal(HttpStatusCode.Unauthorized, (await anon.PostAsJsonAsync("/api/account/login",
			new { email = account.Email, password = Password })).StatusCode);
		Assert.True((await anon.PostAsJsonAsync("/api/account/register",
			new { email = account.Email, firstName = "Новий", lastName = "Акаунт", role = "Administrator" }))
				.IsSuccessStatusCode);
		using var scope = fixture.Services.CreateScope();
		var deleted = await scope.ServiceProvider.GetRequiredService<CognitiveLoadDbContext>()
			.Users.FindAsync(account.Id);
		Assert.True(deleted!.IsDeleted);
		Assert.NotEqual(account.Email, deleted.Email);
		Assert.EndsWith("@invalid.local", deleted.Email);
		Assert.Null(deleted.PasswordHash);
	}

	/// <summary>
	/// Перевіряє сценарій «Public_experiments_self_enrollment_account_bound_access_and_repeat_policy_are_enforced».
	/// </summary>
	[Fact]
	public async Task Public_experiments_self_enrollment_account_bound_access_and_repeat_policy_are_enforced()
	{
		using var admin = fixture.CreateClient();
		var participant = await Register("Participant");
		using var c = participant.Client;
		var privateId = await PublishExperimentAsync(admin, false, false);
		var publicId = await PublishExperimentAsync(admin, true, false);
		var repeatId = await PublishExperimentAsync(admin, true, true);
		var catalog = await c.GetFromJsonAsync<JsonElement[]>("/api/account/experiments");
		Assert.DoesNotContain(catalog!, x => x.GetProperty("id").GetGuid() == privateId);
		Assert.Contains(catalog!, x => x.GetProperty("id").GetGuid() == publicId);
		Assert.Equal(HttpStatusCode.NotFound, (await c.PostAsJsonAsync($"/api/account/experiments/{privateId}/enter",
			new { })).StatusCode);
		var token = await GrantAccessAsync(c, publicId);
		using var anon = await Anonymous();
		Assert.Equal(HttpStatusCode.Unauthorized, (await StartSessionAsync(anon, token)).StatusCode);
		using var started = await StartSessionAsync(c, token);
		Assert.True(started.IsSuccessStatusCode, await started.Content.ReadAsStringAsync());
		var sessionId = (await started.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("sessionId").GetGuid();
		using (var scope = fixture.Services.CreateScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<CognitiveLoadDbContext>();
			var session = (await db.Sessions.FindAsync(sessionId))!;
			db.Entry(session).Property(x => x.Status)
				.CurrentValue = CognitiveLoad.Domain.Sessions.SessionStatus.Completed;
			db.Entry(session).Property(x => x.FinishedAt).CurrentValue = DateTimeOffset.UtcNow;
			await db.SaveChangesAsync();
		}

		Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync($"/api/account/experiments/{publicId}/enter",
			new { })).StatusCode);
		Assert.Equal(HttpStatusCode.BadRequest, (await StartSessionAsync(c, token)).StatusCode);
		var repeatToken = await GrantAccessAsync(c, repeatId);
		Assert.True((await StartSessionAsync(c, repeatToken)).IsSuccessStatusCode);
		catalog = await c.GetFromJsonAsync<JsonElement[]>("/api/account/experiments");
		var own = catalog!.Single(x => x.GetProperty("id").GetGuid() == publicId);
		Assert.True(own.GetProperty("mine").GetBoolean());
		Assert.True(own.GetProperty("selfEnrolled").GetBoolean());
		Assert.True(own.GetProperty("completed").GetBoolean());
	}

	/// <summary>
	/// Перевіряє сценарій «Registration_mail_and_legacy_link_validation_preserve_administrator_destination».
	/// </summary>
	[Fact]
	public async Task Registration_mail_and_legacy_link_validation_preserve_administrator_destination()
	{
		using var c = await Anonymous();
		var email = Guid.NewGuid() + "@test.local";
		Assert.True((await c.PostAsJsonAsync("/api/account/register",
			new { email, firstName = "Олена", lastName = "Коваль", role = "Administrator" })).IsSuccessStatusCode);
		var body = Mail.Messages.Last(x => x.Email == email).Body;
		Assert.Contains("https://localhost:7073/Account", WebUtility.HtmlDecode(body));
		Assert.Contains("background:#211d1a", body);
		var link = Link(email);
		var validation = await c.GetFromJsonAsync<JsonElement>($"/api/account/link?screen=complete&id={link.Id}&token={Uri.EscapeDataString(link.Token)}");
		Assert.Equal("Administrator", validation.GetProperty("role").GetString());
		Assert.Equal("https://localhost:7073", validation.GetProperty("destination").GetString());
		Assert.True((await c.PostAsJsonAsync("/api/account/complete",
			new { id = link.Id, token = link.Token, password = Password })).IsSuccessStatusCode);
		Assert.True((await c.PostAsJsonAsync("/api/account/login", new { email, password = Password }))
			.IsSuccessStatusCode);
		var me = await c.GetFromJsonAsync<JsonElement>("/api/account/me");
		Assert.Equal("Олена", me.GetProperty("firstName").GetString());
		Assert.Equal("Коваль", me.GetProperty("lastName").GetString());
	}

	/// <summary>
	/// Перевіряє сценарій «Visibility_and_invitation_consent_are_enforced_and_removal_preserves_account_and_other_administrators».
	/// </summary>
	[Fact]
	public async Task Visibility_and_invitation_consent_are_enforced_and_removal_preserves_account_and_other_administrators()
	{
		var participant = await Register("Participant");
		using var c = participant.Client;
		using var admin = fixture.CreateClient();
		var second = await Register();
		using var other = second.Client;
		var profile = Profile();
		profile.AllowExperimentInvitations = true;
		Assert.True((await c.PostAsJsonAsync("/api/account/profile", new { name = "Приватний учасник", profile }))
			.IsSuccessStatusCode);
		var me = await c.GetFromJsonAsync<JsonElement>("/api/account/me");
		Assert.False(me.GetProperty("profile").GetProperty("allowExperimentInvitations").GetBoolean());
		var catalog = await admin.GetFromJsonAsync<JsonElement>("/api/admin/participants/all");
		Assert.DoesNotContain(catalog.GetProperty("participants").EnumerateArray(),
			x => x.GetProperty("id").GetGuid() == participant.Id);
		Assert.Equal(HttpStatusCode.NotFound,
			(await other.GetAsync($"/api/admin/participants/{participant.Id}/profile")).StatusCode);
		foreach (var owner in new[]
		{
			admin,
			other
		}

		)
		{
			Assert.True((await owner.PostAsJsonAsync("/api/admin/participants/invite",
				new { email = participant.Email })).IsSuccessStatusCode);
			var invite = Link(participant.Email);
			Assert.True((await c.PostAsJsonAsync($"/api/invitations/{invite.Id}/accept",
				new { token = invite.Token })).IsSuccessStatusCode);
			await ApiFixture.PrepareCsrfAsync(c);
		}

		Assert.Equal(HttpStatusCode.OK,
			(await admin.GetAsync($"/api/admin/participants/{participant.Id}/profile")).StatusCode);
		Assert.True((await admin.PostAsJsonAsync($"/api/admin/participants/{participant.Id}/remove", new { }))
			.IsSuccessStatusCode);
		Assert.Equal(HttpStatusCode.NotFound,
			(await admin.GetAsync($"/api/admin/participants/{participant.Id}/profile")).StatusCode);
		Assert.Equal(HttpStatusCode.OK,
			(await other.GetAsync($"/api/admin/participants/{participant.Id}/profile")).StatusCode);
		Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/api/account/me")).StatusCode);
		var own = await other.GetFromJsonAsync<JsonElement>("/api/admin/participants");
		Assert.Contains(own.GetProperty("participants").EnumerateArray(),
			x => x.GetProperty("id").GetGuid() == participant.Id);
		profile.IsPublic = true;
		profile.AllowExperimentInvitations = false;
		Assert.True((await c.PostAsJsonAsync("/api/account/profile", new { name = "Публічний учасник", profile }))
			.IsSuccessStatusCode);
		catalog = await admin.GetFromJsonAsync<JsonElement>("/api/admin/participants/all");
		Assert.Contains(catalog.GetProperty("participants").EnumerateArray(),
			x => x.GetProperty("id").GetGuid() == participant.Id);
		Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/admin/participants/invite",
			new { email = participant.Email })).StatusCode);
		profile.AllowExperimentInvitations = true;
		Assert.True((await c.PostAsJsonAsync("/api/account/profile", new { name = "Публічний учасник", profile }))
			.IsSuccessStatusCode);
		var mailsBefore = Mail.Messages.Count;
		var added = await admin.PostAsJsonAsync("/api/admin/participants/add", new { email = participant.Email });
		Assert.True(added.IsSuccessStatusCode);
		Assert.Equal(mailsBefore, Mail.Messages.Count);
		var pending = await added.Content.ReadFromJsonAsync<JsonElement>();
		profile.AllowExperimentInvitations = false;
		Assert.True((await c.PostAsJsonAsync("/api/account/profile", new { name = "Публічний учасник", profile }))
			.IsSuccessStatusCode);
		Assert.Equal(HttpStatusCode.BadRequest,
			(await admin.PostAsJsonAsync($"/api/admin/participants/{pending.GetProperty("id").GetGuid()}/resend",
			new { })).StatusCode);
		Assert.Equal(mailsBefore, Mail.Messages.Count);
		profile.AllowExperimentInvitations = true;
		Assert.True((await c.PostAsJsonAsync("/api/account/profile", new { name = "Публічний учасник", profile }))
			.IsSuccessStatusCode);
		Assert.True((await admin.PostAsJsonAsync($"/api/admin/participants/{pending.GetProperty("id")
			.GetGuid()}/resend",
			new { })).IsSuccessStatusCode);
		Assert.Equal(mailsBefore + 1, Mail.Messages.Count);
	}

	/// <summary>
	/// Перевіряє сценарій «Public_directory_requires_an_administrator_and_cannot_expose_pending_accounts».
	/// </summary>
	[Fact]
	public async Task Public_directory_requires_an_administrator_and_cannot_expose_pending_accounts()
	{
		using var anon = await Anonymous();
		var participant = await Register("Participant");
		using var c = participant.Client;
		Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/admin/participants/all")).StatusCode);
		Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/admin/participants/all")).StatusCode);
		var email = Guid.NewGuid() + "@test.local";
		var profile = Profile();
		profile.IsPublic = true;
		Assert.True((await anon.PostAsJsonAsync("/api/account/register",
			new { email, firstName = "Ще", lastName = "Не підтверджений", role = "Participant", profile }))
				.IsSuccessStatusCode);
		using var admin = fixture.CreateClient();
		var catalog = await admin.GetFromJsonAsync<JsonElement>("/api/admin/participants/all");
		Assert.DoesNotContain(catalog.GetProperty("participants").EnumerateArray(),
			x => x.GetProperty("email").GetString() == email);
	}

	/// <summary>
	/// Перевіряє сценарій «Experiment_invitation_creates_one_assignment_and_profile_snapshot_is_stable».
	/// </summary>
	[Fact]
	public async Task Experiment_invitation_creates_one_assignment_and_profile_snapshot_is_stable()
	{
		using var admin = fixture.CreateClient();
		var create = await admin.PostAsJsonAsync("/api/admin/experiments", new { title = "Запрошений експеримент" });
		var experiment = (await create.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
		var definition = await admin.PostAsJsonAsync($"/api/admin/experiments/{experiment}/interfaces",
			new { name = "Інтерфейс", startUrl = "https://example.test/", versionLabel = "v1",
				defaultPresentationOrder = 1 });
		var interfaceId = (await definition.Content.ReadFromJsonAsync<JsonElement>())
			.GetProperty("interfaces")[0].GetProperty("id").GetGuid();
		Assert.True((await admin.PostAsJsonAsync($"/api/admin/experiments/{experiment}/interfaces/{interfaceId}/tasks",
			new { title = "Завдання", instructions = "Пройдіть завдання", defaultPresentationOrder = 1,
				completionMode = 1 })).IsSuccessStatusCode);
		Assert.True((await admin.PostAsync($"/api/admin/experiments/{experiment}/publish", null)).IsSuccessStatusCode);
		var(c, email, id) = await Register("Participant");
		using (c)
		{
			Assert.True((await admin.PostAsJsonAsync("/api/admin/participants/invite",
				new { email, experimentId = experiment })).IsSuccessStatusCode);
			var invite = Link(email);
			var accepts = await Task.WhenAll(Enumerable.Range(0, 2)
				.Select(_ => c.PostAsJsonAsync($"/api/invitations/{invite.Id}/accept",
				new { token = invite.Token })));
			Assert.All(accepts, AllExperiment_invitation_creates_one_assignment_and_profile_snapshot_is_stable);
			await ApiFixture.PrepareCsrfAsync(c);
			var access = await admin.PostAsJsonAsync($"/api/admin/experiments/{experiment}/access-links", new { });
			var accessToken = (await access.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("rawToken")
				.GetString();
			using var request = new HttpRequestMessage(HttpMethod.Post, "/api/public/sessions")
			{
				Content = JsonContent.Create(new { })
			};
			request.Headers.Add("X-Experiment-Access-Token", accessToken);
			var session = await c.SendAsync(request);
			Assert.True(session.IsSuccessStatusCode);
			var sessionId = (await session.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("sessionId").GetGuid();
			var profile = Profile();
			profile.Age = 40;
			Assert.True((await c.PostAsJsonAsync("/api/account/profile", new { name = "Оновлене ім’я", profile }))
				.IsSuccessStatusCode);
			using var s = fixture.Services.CreateScope();
			var db = s.ServiceProvider.GetRequiredService<CognitiveLoadDbContext>();
			Assert.Equal(1,
				await db.Set<ExperimentAssignment>().CountAsync(x => x.ExperimentId == experiment
					&& x.ParticipantId == id));
			var snapshot = await db.Sessions.Where(x => x.Id == sessionId).Select(x => EF.Property<string>(x,
				"ParticipantProfileSnapshot")).SingleAsync();
			Assert.Equal(29, JsonDocument.Parse(snapshot).RootElement.GetProperty("Age").GetInt32());
			var invitation = (await db.Set<Invitation>().FindAsync(invite.Id))!;
			var another = await Register();
			using (another.Client)
			{
				Assert.Equal(HttpStatusCode.NotFound,
					(await another.Client.PostAsJsonAsync($"/api/admin/participants/{invite.Id}/cancel",
					new { })).StatusCode);
				var list = await another.Client.GetFromJsonAsync<JsonElement>("/api/admin/participants");
				Assert.Empty(list.GetProperty("participants").EnumerateArray());
			}
		}
	}

	#endregion


	#region Приватні методи

	static ParticipantProfile Profile()
	{
		return new()
		{
			Age = 29,
			Activity = "it",
			Gender = "undisclosed"
		};
	}

	async Task<HttpClient> Anonymous()
	{
		var c = fixture.CreateAnonymousClient();
		await ApiFixture.PrepareCsrfAsync(c);
		return c;
	}

	(Guid Id, string Token) Link(string email)
	{
		var body = Mail.Messages.Last(x => x.Email.Equals(email, StringComparison.OrdinalIgnoreCase)).Body;
		var url = WebUtility.HtmlDecode(Regex.Match(body, "href=\"([^\"]+)\"").Groups[1].Value);
		if (!string.IsNullOrEmpty(url))
		{
			var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(new Uri(url).Query);
			return (Guid.Parse(query["id"]!), query["token"]!);
		}

		// Наявні облікові записи отримують повідомлення без токена; для перевірки попереднього формату його створює тестовий провайдер.
		using var scope = fixture.Services.CreateScope();
		var db = scope.ServiceProvider.GetRequiredService<CognitiveLoadDbContext>();
		var invitation = db.Set<Invitation>().Where(x => x.Email == email.ToUpperInvariant()
			&& x.Status == "Pending").OrderByDescending(x => x.CreatedAt).First();
		var protector = scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.DataProtection.IDataProtectionProvider>()
			.CreateProtector("CognitiveLoad.Invitation.v1");
		return (invitation.Id, protector.Protect(invitation.Id + ":" + invitation.TokenVersion));
	}

	async Task<(HttpClient Client, string Email, Guid Id)> Register(string role = "Administrator")
	{
		var c = await Anonymous();
		var email = Guid.NewGuid() + "@test.local";
		Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync("/api/account/register",
			new { email, name = "Тест", role, profile = Profile() })).StatusCode);
		var link = Link(email);
		var response = await c.PostAsJsonAsync("/api/account/complete",
			new { id = link.Id, token = link.Token, password = Password });
		Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
		Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync("/api/account/login",
			new { email, password = Password })).StatusCode);
		await ApiFixture.PrepareCsrfAsync(c);
		return (c, email, link.Id);
	}

	private async Task<Guid> PublishExperimentAsync(HttpClient admin, bool isPublic, bool repeat)
	{
		var created = await admin.PostAsJsonAsync("/api/admin/experiments",
			new { title = "Каталог", isPublic, allowRepeatParticipation = repeat });
		Assert.True(created.IsSuccessStatusCode);
		var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
		var definition = await admin.PostAsJsonAsync($"/api/admin/experiments/{id}/interfaces",
			new { name = "Сайт", startUrl = "https://example.test/", versionLabel = "v1",
				defaultPresentationOrder = 1 });
		var iface = (await definition.Content.ReadFromJsonAsync<JsonElement>())
			.GetProperty("interfaces")[0].GetProperty("id").GetGuid();
		Assert.True((await admin.PostAsJsonAsync($"/api/admin/experiments/{id}/interfaces/{iface}/tasks",
			new { title = "Завдання", instructions = "Виконайте", defaultPresentationOrder = 1,
				completionMode = 1 })).IsSuccessStatusCode);
		Assert.True((await admin.PostAsync($"/api/admin/experiments/{id}/publish", null)).IsSuccessStatusCode);
		return id;
	}

	private async Task<string> GrantAccessAsync(HttpClient c, Guid id)
	{
		var response = await c.PostAsJsonAsync($"/api/account/experiments/{id}/enter", new { });
		Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
		return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString()!;
	}

	private async Task<HttpResponseMessage> StartSessionAsync(HttpClient client, string token)
	{
		using var request = new HttpRequestMessage(HttpMethod.Post, "/api/public/sessions")
		{
			Content = JsonContent.Create(new { })
		};
		request.Headers.Add("X-Experiment-Access-Token", token);
		return await client.SendAsync(request);
	}

	private void AllExperiment_invitation_creates_one_assignment_and_profile_snapshot_is_stable(HttpResponseMessage r)
	{
		Assert.Equal(HttpStatusCode.OK, r.StatusCode);
	}

	#endregion
}
