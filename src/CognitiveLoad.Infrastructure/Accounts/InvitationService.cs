using CognitiveLoad.Application.Accounts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using System.Security.Claims;
using CognitiveLoad.Infrastructure.Persistence;
using CognitiveLoad.Infrastructure.Security;
using CognitiveLoad.Domain.Experiments;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.DataProtection;
using static CognitiveLoad.Infrastructure.Accounts.AccountService;

namespace CognitiveLoad.Infrastructure.Accounts;

public class InvitationService(CognitiveLoadDbContext databaseDependency, IAccountMail mailDependency,
	IDataProtectionProvider protectionDependency, IConfiguration configurationDependency,
	UserManager<Account> usersDependency, SignInManager<Account> signInDependency) : IInvitationService
{

	#region Публічні методи

	/// <summary>
	/// Повертає дані поточного компонента.
	/// </summary>
	public async Task<OperationResult> ListAsync(ClaimsPrincipal p, string? search)
	{
		var db = databaseDependency;
		var id = Id(p);
		var term = (search ?? "").Trim();
		var participants = await db.Set<AdministratorParticipant>().Where(x => x.AdministratorId == id)
			.Join(db.Users, x => x.ParticipantId, x => x.Id, (link,
			u) => new { u.Id, name = u.DisplayName, u.Email, link.CreatedAt, sent = db.Set<Invitation>()
				.Any(i => i.AdministratorId == id && i.RecipientId == u.Id && i.DeliveryStatus == "Sent") })
				.Where(x => x.Email != null && (term == "" || x.name.Contains(term) || x.Email!.Contains(term)))
				.ToArrayAsync();
		var invitations = await db.Set<Invitation>().Where(x => x.AdministratorId == id && x.Status != "Accepted"
			&& x.Status != "Cancelled" && (term == "" || x.Email.Contains(term)))
			.OrderByDescending(x => x.CreatedAt).ToArrayAsync();
		return OperationResult.Ok(new { participants, invitations = invitations.Select(x => new { x.Id, x.Email,
			x.ExperimentId, status = Status(x), x.DeliveryStatus, x.CreatedAt, x.SentAt, x.ExpiresAt }) });
	}

	/// <summary>
	/// Повертає дані поточного компонента.
	/// </summary>
	public async Task<OperationResult> AllAsync(ClaimsPrincipal p)
	{
		var db = databaseDependency;
		var owner = Id(p);
		var participants = await (
			from profile in db.Set<ParticipantProfile>()join u in db.Users on profile.AccountId equals u.Id
			where profile.IsPublic && u.EmailConfirmed && db.UserRoles.Any(r => r.UserId == u.Id
				&& db.Roles.Any(role => role.Id == r.RoleId && role.Name == "Participant"))orderby u.DisplayName
			select new
			{
				u.Id,
				name = u.DisplayName,
				u.Email,
				profile.AllowExperimentInvitations,
				isMine = db.Set<AdministratorParticipant>().Any(x => x.AdministratorId == owner
					&& x.ParticipantId == u.Id)
			}

		).ToArrayAsync();
		return OperationResult.Ok(new { participants });
	}

	/// <summary>
	/// Повертає профіль вибраного користувача.
	/// </summary>
	public async Task<OperationResult> ByIdProfileAsync(Guid id, ClaimsPrincipal p)
	{
		var db = databaseDependency;
		var profile = await db.Set<ParticipantProfile>().FindAsync(id);
		if (profile is null || (!profile.IsPublic && !await db.Set<AdministratorParticipant>()
			.AnyAsync(x => x.AdministratorId == Id(p) && x.ParticipantId == id)))
		{
			return OperationResult.NotFound();
		}

		var u = await db.Users.SingleOrDefaultAsync(x => x.Id == id && x.EmailConfirmed);
		return u is null ? OperationResult.NotFound() : OperationResult.Ok(new { u.Id, name = u.DisplayName,
			u.FirstName, u.LastName, u.Email, profile });
	}

	/// <summary>
	/// Видаляє вибраного користувача зі списку.
	/// </summary>
	public async Task<OperationResult> ByIdRemoveAsync(Guid id, ClaimsPrincipal p)
	{
		var db = databaseDependency;
		var owner = Id(p);
		var relationship = await db.Set<AdministratorParticipant>().FindAsync(owner, id);
		if (relationship is null)
		{
			return OperationResult.NotFound();
		}

		await using var tx = await db.Database.BeginTransactionAsync();
		var ownGroups = db.Set<ParticipantGroup>().Where(x => x.AdministratorId == owner).Select(x => x.Id);
		db.RemoveRange(await db.Set<ParticipantGroupMember>().Where(x => x.ParticipantId == id
			&& ownGroups.Contains(x.GroupId)).ToArrayAsync());
		db.Remove(relationship);
		var email = (await db.Users.FindAsync(id))!.NormalizedEmail;
		var pending = await db.Set<Invitation>().Where(x => x.AdministratorId == owner && x.Email == email
			&& x.Status == "Pending").ToArrayAsync();
		foreach (var invitation in pending)
		{
			invitation.Status = "Cancelled";
			invitation.TokenVersion = Guid.NewGuid();
		}

		await db.SaveChangesAsync();
		await tx.CommitAsync();
		return OperationResult.Ok(new { message = "Учасника прибрано з вашого списку. Його акаунт збережено." });
	}

	/// <summary>
	/// Додає запис поточного компонента.
	/// </summary>
	public async Task<OperationResult> AddAsync(AccountCommand command, ClaimsPrincipal p)
	{
		var i = AccountInput.From(command);
		var db = databaseDependency;
		if (!new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(i.Email) || i.Email.Length > 256)
		{
			throw new ArgumentException("Вкажіть коректну пошту.");
		}

		var owner = Id(p);
		var email = i.Email.Trim().ToUpperInvariant();
		var recipient = await db.Users.SingleOrDefaultAsync(x => x.NormalizedEmail == email);
		if (recipient is not null && await db.Set<ParticipantProfile>().AnyAsync(x => x.AccountId == recipient.Id
			&& x.IsPublic && !x.AllowExperimentInvitations) && !await db.Set<AdministratorParticipant>()
			.AnyAsync(x => x.AdministratorId == owner && x.ParticipantId == recipient.Id))
		{
			return OperationResult.BadRequest(new { message = "Цей учасник не погодився отримувати запрошення." });
		}

		var invitation = await db.Set<Invitation>().FirstOrDefaultAsync(x => x.AdministratorId == owner
			&& x.Email == email && x.ExperimentId == null && x.Status == "Pending");
		if (invitation is null)
		{
			invitation = new Invitation
			{
				AdministratorId = owner,
				Email = email
			};
			db.Add(invitation);
			await db.SaveChangesAsync();
		}

		return OperationResult.Ok(new { message = "Учасника додано до списку. Натисніть іконку листа, щоб надіслати запрошення.",
			invitation.Id });
	}

	/// <summary>
	/// Обробляє операцію «InviteAsync» для поточного компонента.
	/// </summary>
	public async Task<OperationResult> InviteAsync(AccountCommand command, ClaimsPrincipal p)
	{
		var i = AccountInput.From(command);
		var db = databaseDependency;
		var mail = mailDependency;
		var protection = protectionDependency;
		var config = configurationDependency;
		if (!new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(i.Email) || i.Email.Length > 256)
		{
			throw new ArgumentException("Вкажіть коректну пошту.");
		}

		var owner = Id(p);
		await CheckExperiment(db, i.ExperimentId, owner);
		var email = i.Email.Trim().ToUpperInvariant();
		var recipient = await db.Users.SingleOrDefaultAsync(x => x.NormalizedEmail == email);
		if (recipient is not null && await db.Set<ParticipantProfile>().AnyAsync(x => x.AccountId == recipient.Id
			&& x.IsPublic && !x.AllowExperimentInvitations) && !await db.Set<AdministratorParticipant>()
			.AnyAsync(x => x.AdministratorId == owner && x.ParticipantId == recipient.Id))
		{
			return OperationResult.BadRequest(new { message = "Цей учасник не погодився отримувати запрошення." });
		}

		var invitation = await db.Set<Invitation>().FirstOrDefaultAsync(x => x.AdministratorId == owner
			&& x.Email == email && x.ExperimentId == i.ExperimentId && x.Status == "Pending");
		if (invitation is null)
		{
			invitation = new Invitation
			{
				AdministratorId = owner,
				Email = email,
				ExperimentId = i.ExperimentId
			};
			db.Add(invitation);
			await db.SaveChangesAsync();
		}

		if (i.ExperimentId is Guid assigned && recipient is { EmailConfirmed: true }
			&& !await db.Set<ExperimentAssignment>().AnyAsync(x => x.ExperimentId == assigned
			&& x.ParticipantId == recipient.Id))
		{
			db.Add(new ExperimentAssignment { ExperimentId = assigned, ParticipantId = recipient.Id });
			await db.SaveChangesAsync();
		}

		if (Due(invitation.SentAt))
		{
			await Send(invitation, db, mail, protection, config);
		}

		return OperationResult.Ok(new { message = "Запрошення підготовлено.", invitation.Id,
			invitation.DeliveryStatus });
	}

	/// <summary>
	/// Повторно надсилає вибране запрошення.
	/// </summary>
	public async Task<OperationResult> ByIdResendAsync(Guid id, ClaimsPrincipal p)
	{
		var db = databaseDependency;
		var mail = mailDependency;
		var protection = protectionDependency;
		var config = configurationDependency;
		var invitation = await db.Set<Invitation>().SingleOrDefaultAsync(x => x.Id == id && x.AdministratorId == Id(p));
		if (invitation is null)
		{
			return OperationResult.NotFound();
		}

		if (invitation.Status is "Accepted" or "Cancelled")
		{
			return OperationResult.BadRequest(new { message = "Запрошення вже завершене." });
		}

		var recipient = await db.Users.SingleOrDefaultAsync(x => x.NormalizedEmail == invitation.Email);
		if (recipient is not null && await db.Set<ParticipantProfile>().AnyAsync(x => x.AccountId == recipient.Id
			&& x.IsPublic && !x.AllowExperimentInvitations) && !await db.Set<AdministratorParticipant>()
			.AnyAsync(x => x.AdministratorId == Id(p) && x.ParticipantId == recipient.Id))
		{
			return OperationResult.BadRequest(new { message = "Цей учасник не погодився отримувати запрошення." });
		}

		if (!Due(invitation.SentAt))
		{
			return OperationResult.Json(new { message = "Зачекайте хвилину перед повторним надсиланням." },
				statusCode: 429);
		}

		await CheckExperiment(db, invitation.ExperimentId, Id(p));
		invitation.TokenVersion = Guid.NewGuid();
		invitation.ExpiresAt = DateTimeOffset.UtcNow.AddDays(7);
		invitation.Status = "Pending";
		await Send(invitation, db, mail, protection, config);
		return OperationResult.Ok(new { message = "Лист надіслано.", invitation.DeliveryStatus });
	}

	/// <summary>
	/// Скасовує вибране запрошення.
	/// </summary>
	public async Task<OperationResult> ByIdCancelAsync(Guid id, ClaimsPrincipal p)
	{
		var db = databaseDependency;
		var invitation = await db.Set<Invitation>().SingleOrDefaultAsync(x => x.Id == id && x.AdministratorId == Id(p));
		if (invitation is null)
		{
			return OperationResult.NotFound();
		}

		if (invitation.Status == "Accepted")
		{
			return OperationResult.BadRequest(new { message = "Запрошення вже прийняте." });
		}

		invitation.Status = "Cancelled";
		invitation.TokenVersion = Guid.NewGuid();
		await db.SaveChangesAsync();
		return OperationResult.Ok(new { message = "Запрошення скасовано." });
	}

	/// <summary>
	/// Повертає запис за ідентифікатором.
	/// </summary>
	public async Task<OperationResult> ByIdAsync(Guid id, string token)
	{
		var db = databaseDependency;
		var protection = protectionDependency;
		var invitation = await Get(db, protection, id, token);
		if (invitation is null || Status(invitation)is "Cancelled" or "Expired")
		{
			return InvalidLink();
		}

		var sender = await db.Users.FindAsync(invitation.AdministratorId);
		var experiment = invitation.ExperimentId is null ? null : await db.Experiments.FindAsync(invitation.ExperimentId);
		return OperationResult.Ok(new { invitation.Id, invitation.Email, status = Status(invitation),
			invitedBy = sender!.DisplayName, experiment = experiment?.Title,
			accountExists = await db.Users.AnyAsync(x => x.NormalizedEmail == invitation.Email && x.EmailConfirmed) });
	}

	/// <summary>
	/// Приймає вибране запрошення.
	/// </summary>
	public async Task<OperationResult> ByIdAcceptAsync(Guid id, AccountCommand command, ClaimsPrincipal p)
	{
		var input = AccountInput.From(command);
		var db = databaseDependency;
		var protection = protectionDependency;
		var users = usersDependency;
		var signIn = signInDependency;
		for (var attempt = 0;; attempt++)
		{
			try
			{
				await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
				var invitation = await Get(db, protection, id, input.Token!);
				if (invitation is null || Status(invitation)is "Expired" or "Cancelled")
				{
					return InvalidLink();
				}

				Account? u = null;
				if (p.Identity?.IsAuthenticated == true)
				{
					u = await users.GetUserAsync(p);
				}

				var existing = await users.FindByEmailAsync(invitation.Email);
				if (existing is { EmailConfirmed: true } && (u is null || u.Id != existing.Id))
				{
					return OperationResult.Json(new { message = "Увійдіть акаунтом із поштою запрошення. За потреби спочатку вийдіть із поточного акаунта." },
						statusCode: 409);
				}

				if (u is not null && u.NormalizedEmail != invitation.Email)
				{
					return OperationResult.Json(new { message = "Запрошення адресоване іншій пошті." },
						statusCode: 409);
				}

				if (invitation.Status == "Accepted")
				{
					return u?.Id == invitation.RecipientId ? OperationResult.Ok(new { message = "Запрошення вже прийняте." }) : InvalidLink();
				}

				await CheckExperiment(db, invitation.ExperimentId, invitation.AdministratorId);
				if (u is null)
				{
					input.Email = invitation.Email;
					input.Role = "Participant";
					if (input.Profile is not null)
					{
						Validate(input, true);
					}
					else if (string.IsNullOrWhiteSpace(input.Password))
					{
						throw new ArgumentException("Встановіть пароль.");
					}

					if (string.IsNullOrWhiteSpace(input.Name))
					{
						input.Name = "Новий учасник";
					}

					if (existing is null)
					{
						u = new Account
						{
							Id = Guid.NewGuid(),
							Email = invitation.Email,
							UserName = invitation.Email,
							DisplayName = input.Name.Trim(),
							FirstName = input.FirstName ?? (input.Profile is null ? "" : input.Name.Trim()),
							LastName = input.LastName ?? "",
							EmailConfirmed = true
						};
						Check(await users.CreateAsync(u, input.Password!));
					}
					else
					{
						u = existing;
						SetName(u, input);
						u.EmailConfirmed = true;
						u.PendingRole = null;
						Check(await users.AddPasswordAsync(u, input.Password!));
						Check(await users.UpdateAsync(u));
					}
				}

				if (!await users.IsInRoleAsync(u, "Participant"))
				{
					if (input.Profile is not null)
					{
						ValidateProfile(input.Profile);
						var profile = await db.Set<ParticipantProfile>().FindAsync(u.Id);
						if (profile is null)
						{
							input.Profile!.AccountId = u.Id;
							input.Profile.AgeUpdatedAt = DateTimeOffset.UtcNow;
							db.Add(input.Profile);
						}
						else
						{
							CopyProfile(input.Profile!, profile);
						}
					}

					await AddRole(u, "Participant", users, db);
				}

				if (!await db.Set<AdministratorParticipant>()
					.AnyAsync(x => x.AdministratorId == invitation.AdministratorId && x.ParticipantId == u.Id))
				{
					db.Add(new AdministratorParticipant { AdministratorId = invitation.AdministratorId,
						ParticipantId = u.Id });
				}

				if (invitation.ExperimentId is Guid experimentId && !await db.Set<ExperimentAssignment>()
					.AnyAsync(x => x.ExperimentId == experimentId && x.ParticipantId == u.Id))
				{
					db.Add(new ExperimentAssignment { ExperimentId = experimentId, ParticipantId = u.Id });
				}

				invitation.Status = "Accepted";
				invitation.AcceptedAt = DateTimeOffset.UtcNow;
				invitation.RecipientId = u.Id;
				await db.SaveChangesAsync();
				await tx.CommitAsync();
				if (p.Identity?.IsAuthenticated == true)
				{
					await signIn.RefreshSignInAsync(u);
				}

				return OperationResult.Ok(new { message = "Запрошення прийнято. Ви можете увійти та продовжити." });
			}
			catch (Exception e)when (attempt < 2
				&& e.GetBaseException()is Npgsql.PostgresException { SqlState: "40001" })
			{
				databaseDependency.ChangeTracker.Clear();
			}
		}
	}

	#endregion


	#region Приватні методи

	static Guid Id(ClaimsPrincipal p)
	{
		return Guid.Parse(p.FindFirstValue(ClaimTypes.NameIdentifier)!);
	}

	static string Status(Invitation i)
	{
		return i.Status == "Pending" && i.ExpiresAt <= DateTimeOffset.UtcNow ? "Expired" : i.Status;
	}

	static async Task CheckExperiment(CognitiveLoadDbContext db, Guid? id, Guid owner)
	{
		if (id is not null && !await db.Experiments.AnyAsync(x => x.Id == id && EF.Property<Guid?>(x,
			"OwnerAccountId") == owner && x.Status == ExperimentStatus.Published))
		{
			throw new ArgumentException("Оберіть власний опублікований експеримент.");
		}
	}

	static IDataProtector Protector(IDataProtectionProvider p)
	{
		return p.CreateProtector("CognitiveLoad.Invitation.v1");
	}

	static async Task<Invitation?> Get(CognitiveLoadDbContext db, IDataProtectionProvider p, Guid id, string token)
	{
		var i = await db.Set<Invitation>().FindAsync(id);
		if (i is null)
		{
			return null;
		}

		try
		{
			return Protector(p).Unprotect(token) == i.Id + ":" + i.TokenVersion ? i : null;
		}
		catch (System.Security.Cryptography.CryptographicException)
		{
			return null;
		}
	}

	static async Task Send(Invitation i, CognitiveLoadDbContext db, IAccountMail mail,
		IDataProtectionProvider protection, IConfiguration config)
	{
		var sender = (await db.Users.FindAsync(i.AdministratorId))!;
		var experiment = i.ExperimentId is null ? null : await db.Experiments.FindAsync(i.ExperimentId);
		i.SentAt = DateTimeOffset.UtcNow;
		i.DeliveryStatus = "Pending";
		await db.SaveChangesAsync();
		var link = Link(config, "invitation", i.Id, Protector(protection).Protect(i.Id + ":" + i.TokenVersion));
		var existingAccount = await db.Users.AnyAsync(u => u.NormalizedEmail == i.Email && !u.IsDeleted);
		try
		{
			await mail.SendAsync(i.Email, experiment is null ? "Запрошення учасника" : "Запрошення до експерименту",
				existingAccount ? AccountEmailTemplate.Information(experiment is null ? "Нове запрошення" : "Вам призначено тестування",
				$"{sender.DisplayName} " + (experiment is null ? "запрошує вас " : "призначає вам тестування ") + (experiment is null ? "до свого списку учасників." : $"до експерименту «{experiment.Title}»."),
				experiment is null ? "Увійдіть у CognitiveLoad. Запрошення чекає у вашому кабінеті; там ви можете його прийняти або відхилити." : "Увійдіть у CognitiveLoad та відкрийте «Мої експерименти». Тестування вже доступне у вашому кабінеті.") : AccountEmailTemplate.Create(experiment is null ? "Запрошення до досліджень" : "Вам призначено тестування",
				$"{sender.DisplayName} запрошує вас " + (experiment is null ? "стати учасником досліджень у CognitiveLoad." : $"взяти участь в експерименті «{experiment.Title}»."),
				experiment is null ? "Створити акаунт" : "Зареєструватися й пройти тестування", link,
				"Створіть пароль та заповніть профіль. Посилання діє 7 днів. Ви самі вирішуєте, чи приймати запрошення."));
			i.DeliveryStatus = "Sent";
		}
		catch (System.Net.Mail.SmtpException)
		{
			i.DeliveryStatus = "Failed";
		}

		await db.SaveChangesAsync();
	}

	#endregion
}
