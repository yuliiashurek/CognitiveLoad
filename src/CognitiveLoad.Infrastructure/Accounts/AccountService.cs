using CognitiveLoad.Application.Accounts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using System.Security.Claims;
using System.ComponentModel.DataAnnotations;
using CognitiveLoad.Infrastructure.Persistence;
using CognitiveLoad.Infrastructure.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;

namespace CognitiveLoad.Infrastructure.Accounts;

public class AccountService(UserManager<Account> usersDependency, IConfiguration configurationDependency,
	CognitiveLoadDbContext databaseDependency, IAccountMail mailDependency,
		SignInManager<Account> signInDependency) : IAccountService
{
	public IReadOnlyDictionary<string, string> Activities => AccountActivities.Values;


	#region Публічні методи

	/// <summary>
	/// Обробляє операцію «LinkAsync» для облікового запису.
	/// </summary>
	public async Task<OperationResult> LinkAsync(Guid id, string token, string screen)
	{
		var users = usersDependency;
		var config = configurationDependency;
		var u = await users.FindByIdAsync(id.ToString());
		if (MatchesLinkCondition(u, screen))
		{
			return InvalidLink();
		}

		var provider = screen == "complete" ? users.Options.Tokens.EmailConfirmationTokenProvider : users.Options.Tokens.PasswordResetTokenProvider;
		if (!await users.VerifyUserTokenAsync(u, provider, screen == "complete" ? "EmailConfirmation" : "ResetPassword",
			token))
		{
			return InvalidLink();
		}

		var role = u.PendingRole ?? u.LastMode ?? (await users.IsInRoleAsync(u,
			"Administrator") ? "Administrator" : "Participant");
		return OperationResult.Ok(new { message = "Посилання чинне.", role, destination = Destination(config, role) });
	}

	/// <summary>
	/// Повертає доступні напрями діяльності користувача.
	/// </summary>
	public async Task<OperationResult> DestinationsAsync()
	{
		var c = configurationDependency;
		return OperationResult.Ok(new { administrator = c["Accounts:AdministratorUrl"] ?? "https://localhost:7073",
			participant = c["Accounts:ParticipantUrl"] ?? "https://localhost:7016" });
	}

	/// <summary>
	/// Реєструє новий запис і перевіряє передані дані.
	/// </summary>
	public async Task<OperationResult> RegisterAsync(AccountCommand command)
	{
		var input = AccountInput.From(command);
		var users = usersDependency;
		var db = databaseDependency;
		var mail = mailDependency;
		var config = configurationDependency;
		Validate(input, true);
		await using var tx = await db.Database.BeginTransactionAsync();
		var user = await users.FindByEmailAsync(input.Email.Trim());
		if (user is null)
		{
			user = new Account
			{
				Id = Guid.NewGuid(),
				Email = input.Email.Trim(),
				UserName = input.Email.Trim(),
				DisplayName = input.Name.Trim(),
				FirstName = input.FirstName ?? input.Name.Trim(),
				LastName = input.LastName ?? "",
				PendingRole = input.Role
			};
			Check(await users.CreateAsync(user));
			if (input.Role == "Participant")
			{
				input.Profile!.AccountId = user.Id;
				input.Profile.AgeUpdatedAt = DateTimeOffset.UtcNow;
				db.Add(input.Profile);
				await db.SaveChangesAsync();
			}
		}

		string? token = null;
		if (!user.EmailConfirmed && Due(user.LastMailAt))
		{
			user.LastMailAt = DateTimeOffset.UtcNow;
			Check(await users.UpdateAsync(user));
			token = await users.GenerateEmailConfirmationTokenAsync(user);
		}

		await tx.CommitAsync();
		if (token is not null)
		{
			await mail.SendAsync(user.Email!, "Завершення реєстрації",
				AccountEmailTemplate.Create("Завершіть реєстрацію",
				"Підтвердьте свою електронну пошту та встановіть пароль, щоб розпочати роботу в CognitiveLoad.",
				"Завершити реєстрацію", Link(config,
				"complete", user.Id, token, user.PendingRole),
					"Посилання діє 2 години. Якщо ви не реєструвалися, просто проігноруйте цей лист."));
		}

		return OperationResult.Ok(new { message = "Перевірте пошту. Якщо акаунт уже існує, увійдіть або відновіть пароль." });
	}

	/// <summary>
	/// Завершує поточну операцію облікового запису.
	/// </summary>
	public async Task<OperationResult> CompleteAsync(AccountCommand command)
	{
		var i = AccountInput.From(command);
		var users = usersDependency;
		var db = databaseDependency;
		await using var tx = await db.Database.BeginTransactionAsync();
		var u = await users.FindByIdAsync(i.Id.ToString());
		if (u is null || u.EmailConfirmed || !await users.VerifyUserTokenAsync(u,
			users.Options.Tokens.EmailConfirmationTokenProvider, "EmailConfirmation", i.Token!))
		{
			return InvalidLink();
		}

		if (u.PendingRole == "Participant")
		{
			ValidateProfile(await db.Set<ParticipantProfile>().FindAsync(u.Id));
		}

		Check(await users.ConfirmEmailAsync(u, i.Token!));
		Check(await users.AddPasswordAsync(u, i.Password!));
		await AddRole(u, u.PendingRole!, users, db);
		u.PendingRole = null;
		Check(await users.UpdateAsync(u));
		await tx.CommitAsync();
		return OperationResult.Ok(new { message = "Реєстрацію завершено. Тепер увійдіть." });
	}

	/// <summary>
	/// Перевіряє дані входу та створює сеанс користувача.
	/// </summary>
	public async Task<OperationResult> LoginAsync(AccountCommand command)
	{
		var i = AccountInput.From(command);
		var signIn = signInDependency;
		var users = usersDependency;
		var u = await users.FindByEmailAsync(i.Email.Trim());
		if (u is null || u.IsDeleted || !u.EmailConfirmed)
		{
			return OperationResult.Json(new { message = "Неправильна пошта або пароль." }, statusCode: 401);
		}

		var result = await signIn.PasswordSignInAsync(u, i.Password!, false, true);
		return result.Succeeded ? OperationResult.Ok(new { message = "Вхід виконано." }) : OperationResult.Json(new { message = "Неправильна пошта або пароль. Спробуйте пізніше." },
			statusCode: 401);
	}

	/// <summary>
	/// Обробляє запит на відновлення пароля.
	/// </summary>
	public async Task<OperationResult> ForgotAsync(AccountCommand command)
	{
		var i = AccountInput.From(command);
		var users = usersDependency;
		var mail = mailDependency;
		var config = configurationDependency;
		var u = await users.FindByEmailAsync(i.Email.Trim());
		if (u is { EmailConfirmed: true } && Due(u.LastMailAt))
		{
			u.LastMailAt = DateTimeOffset.UtcNow;
			Check(await users.UpdateAsync(u));
			await mail.SendAsync(u.Email!, "Відновлення пароля", AccountEmailTemplate.Create("Відновлення доступу",
				"Ви отримали цей лист, тому що для вашого акаунта було запитано зміну пароля.",
				"Встановити новий пароль", Link(config, "reset", u.Id,
				await users.GeneratePasswordResetTokenAsync(u), u.LastMode ?? (await users.IsInRoleAsync(u,
				"Administrator") ? "Administrator" : "Participant")),
					"Посилання діє 2 години. Якщо ви не запитували зміну пароля, проігноруйте цей лист."));
		}

		return OperationResult.Ok(new { message = "Якщо акаунт існує, лист надіслано. Перевірте пошту." });
	}

	/// <summary>
	/// Установлює новий пароль за токеном відновлення.
	/// </summary>
	public async Task<OperationResult> ResetAsync(AccountCommand command)
	{
		var i = AccountInput.From(command);
		var users = usersDependency;
		var u = await users.FindByIdAsync(i.Id.ToString());
		if (u is null || u.IsDeleted || !u.EmailConfirmed)
		{
			return InvalidLink();
		}

		var r = await users.ResetPasswordAsync(u, i.Token!, i.Password!);
		if (!r.Succeeded)
		{
			return InvalidLink();
		}

		return OperationResult.Ok(new { message = "Пароль оновлено. Увійдіть з новим паролем." });
	}

	/// <summary>
	/// Повертає дані поточного користувача.
	/// </summary>
	public async Task<OperationResult> MeAsync(ClaimsPrincipal p)
	{
		var users = usersDependency;
		var db = databaseDependency;
		var u = (await users.GetUserAsync(p))!;
		var roles = await users.GetRolesAsync(u);
		var profile = await db.Set<ParticipantProfile>().FindAsync(u.Id);
		return OperationResult.Ok(new { u.Id, name = u.DisplayName, u.FirstName, u.LastName, u.Email,
			u.EmailConfirmed, u.CreatedAt, u.UpdatedAt, u.LastMode, roles, profile,
			requiresProfileCompletion = roles.Contains("Participant") && profile is null });
	}

	/// <summary>
	/// Оновлює профіль користувача.
	/// </summary>
	public async Task<OperationResult> ProfileAsync(AccountCommand command, ClaimsPrincipal p)
	{
		var i = AccountInput.From(command);
		var users = usersDependency;
		var db = databaseDependency;
		var u = (await users.GetUserAsync(p))!;
		ValidateName(i);
		SetName(u, i);
		u.UpdatedAt = DateTimeOffset.UtcNow;
		if (await users.IsInRoleAsync(u, "Participant"))
		{
			ValidateProfile(i.Profile);
			var profile = await db.Set<ParticipantProfile>().FindAsync(u.Id);
			if (profile is null)
			{
				i.Profile!.AccountId = u.Id;
				CopyProfile(i.Profile, i.Profile);
				db.Add(i.Profile);
			}
			else
			{
				CopyProfile(i.Profile!, profile);
			}
		}

		Check(await users.UpdateAsync(u));
		await db.SaveChangesAsync();
		return OperationResult.Ok(new { message = "Профіль збережено." });
	}

	/// <summary>
	/// Змінює поточну роль користувача.
	/// </summary>
	public async Task<OperationResult> RoleAsync(AccountCommand command, ClaimsPrincipal p)
	{
		var i = AccountInput.From(command);
		var users = usersDependency;
		var db = databaseDependency;
		var signIn = signInDependency;
		var u = (await users.GetUserAsync(p))!;
		ValidateRole(i.Role);
		if (!await users.IsInRoleAsync(u, i.Role))
		{
			if (i.Role == "Participant")
			{
				ValidateProfile(i.Profile);
				var profile = await db.Set<ParticipantProfile>().FindAsync(u.Id);
				if (profile is null)
				{
					i.Profile!.AccountId = u.Id;
					i.Profile.AgeUpdatedAt = DateTimeOffset.UtcNow;
					db.Add(i.Profile);
				}
				else
				{
					CopyProfile(i.Profile!, profile);
				}
			}

			await AddRole(u, i.Role, users, db);
		}

		await signIn.RefreshSignInAsync(u);
		return OperationResult.Ok(new { message = "Профіль додано." });
	}

	/// <summary>
	/// Змінює режим роботи користувача.
	/// </summary>
	public async Task<OperationResult> ModeAsync(AccountCommand command, ClaimsPrincipal p)
	{
		var i = AccountInput.From(command);
		var users = usersDependency;
		var u = (await users.GetUserAsync(p))!;
		if (!await users.IsInRoleAsync(u, i.Role))
		{
			return OperationResult.Forbid();
		}

		u.LastMode = i.Role;
		Check(await users.UpdateAsync(u));
		return OperationResult.Ok(new { message = "Режим змінено." });
	}

	/// <summary>
	/// Змінює пароль користувача.
	/// </summary>
	public async Task<OperationResult> PasswordAsync(AccountCommand command, ClaimsPrincipal p)
	{
		var i = AccountInput.From(command);
		var users = usersDependency;
		var signIn = signInDependency;
		var u = (await users.GetUserAsync(p))!;
		Check(await users.ChangePasswordAsync(u, i.CurrentPassword!, i.Password!));
		await signIn.RefreshSignInAsync(u);
		return OperationResult.Ok(new { message = "Пароль змінено." });
	}

	/// <summary>
	/// Видаляє запис облікового запису.
	/// </summary>
	public async Task<OperationResult> DeleteAsync(AccountCommand command, ClaimsPrincipal p)
	{
		var i = AccountInput.From(command);
		var users = usersDependency;
		var db = databaseDependency;
		var signIn = signInDependency;
		var u = (await users.GetUserAsync(p))!;
		if (!await users.CheckPasswordAsync(u, i.CurrentPassword ?? ""))
		{
			return OperationResult.BadRequest(new { message = "Неправильний поточний пароль." });
		}

		await using var tx = await db.Database.BeginTransactionAsync();
		var invitations = await db.Set<Invitation>().Where(x => x.AdministratorId == u.Id
			|| x.Email == u.NormalizedEmail).ToArrayAsync();
		foreach (var invitation in invitations)
		{
			if (invitation.Status == "Pending")
			{
				invitation.Status = "Cancelled";
			}

			invitation.TokenVersion = Guid.NewGuid();
			if (invitation.Email == u.NormalizedEmail)
			{
				invitation.Email = "deleted@invalid.local";
			}
		}

		var profile = await db.Set<ParticipantProfile>().FindAsync(u.Id);
		if (profile is not null)
		{
			db.Remove(profile);
		}

		db.RemoveRange(await db.Set<AdministratorParticipant>().Where(x => x.AdministratorId == u.Id
			|| x.ParticipantId == u.Id).ToArrayAsync());
		u.IsDeleted = true;
		u.EmailConfirmed = false;
		u.Email = "deleted-" + u.Id + "@invalid.local";
		u.NormalizedEmail = u.Email.ToUpperInvariant();
		u.UserName = "deleted-" + u.Id;
		u.NormalizedUserName = u.UserName.ToUpperInvariant();
		u.FirstName = "";
		u.LastName = "";
		u.DisplayName = "Видалений акаунт";
		u.PasswordHash = null;
		u.PhoneNumber = null;
		u.LastMode = null;
		u.PendingRole = null;
		Check(await users.UpdateSecurityStampAsync(u));
		Check(await users.UpdateAsync(u));
		await db.SaveChangesAsync();
		await tx.CommitAsync();
		await signIn.SignOutAsync();
		return OperationResult.Ok(new { message = "Акаунт видалено. Результати проведених досліджень збережено без даних профілю." });
	}

	/// <summary>
	/// Завершує сеанс користувача.
	/// </summary>
	public async Task<OperationResult> LogoutAsync(ClaimsPrincipal p)
	{
		var users = usersDependency;
		var signIn = signInDependency;
		var u = await users.GetUserAsync(p);
		if (u is not null)
		{
			Check(await users.UpdateSecurityStampAsync(u));
		}

		await signIn.SignOutAsync();
		return OperationResult.Ok(new { message = "Ви вийшли з акаунта." });
	}

	#endregion


	#region Внутрішні методи

	internal static bool Due(DateTimeOffset? date)
	{
		return date is null || date < DateTimeOffset.UtcNow.AddMinutes(-1);
	}

	internal static OperationResult InvalidLink()
	{
		return OperationResult.BadRequest(new { message = "Посилання недійсне, використане або прострочене. Запросіть новий лист." });
	}

	internal static void Check(IdentityResult result)
	{
		if (!result.Succeeded)
		{
			throw new ArgumentException(string.Join(" ", result.Errors.Select(GetDescription)));
		}
	}

	internal static string Destination(IConfiguration c, string? role)
	{
		return role == "Administrator" ? c["Accounts:AdministratorUrl"] ?? "https://localhost:7073" : c["Accounts:ParticipantUrl"] ?? c["Accounts:PublicUrl"] ?? "https://localhost:7016";
	}

	internal static string Link(IConfiguration c, string screen, Guid id, string token, string? role = "Participant")
	{
		return Destination(c, role)
			.TrimEnd('/') + "/Account?screen=" + screen + "&id=" + id + "&token=" + Uri.EscapeDataString(token);
	}

	internal static void ValidateName(AccountInput i)
	{
		if (i.FirstName is not null || i.LastName is not null)
		{
			if (MatchesValidateNameCondition(i))
			{
				throw new ArgumentException("Вкажіть ім’я та прізвище (до 60 символів кожне).");
			}

			i.FirstName = i.FirstName!.Trim();
			i.LastName = i.LastName!.Trim();
			i.Name = i.FirstName + " " + i.LastName;
		}

		if (string.IsNullOrWhiteSpace(i.Name) || i.Name.Length > 120)
		{
			throw new ArgumentException("Вкажіть ім’я та прізвище до 120 символів.");
		}
	}

	internal static void SetName(Account u, AccountInput i)
	{
		ValidateName(i);
		u.DisplayName = i.Name.Trim();
		u.FirstName = i.FirstName ?? i.Name.Trim();
		u.LastName = i.LastName ?? "";
	}

	internal static void ValidateRole(string role)
	{
		if (role is not ("Administrator" or "Participant"))
		{
			throw new ArgumentException("Оберіть профіль.");
		}
	}

	internal static void Validate(AccountInput i, bool profile)
	{
		ValidateRole(i.Role);
		ValidateName(i);
		if (MatchesValidateCondition(i))
		{
			throw new ArgumentException("Перевірте пошту та ім’я.");
		}

		if (profile && i.Role == "Participant")
		{
			ValidateProfile(i.Profile);
		}
	}

	internal static void ValidateProfile(ParticipantProfile? p)
	{
		if (p is not null && !p.IsPublic)
		{
			p.AllowExperimentInvitations = false;
		}

		if (MatchesValidateProfileCondition(p))
		{
			throw new ArgumentException("Перевірте характеристики. Вік 18-120 років; для «Інше» вкажіть уточнення.");
		}
	}

	internal static void CopyProfile(ParticipantProfile s, ParticipantProfile d)
	{
		d.Age = s.Age;
		d.AgeUpdatedAt = DateTimeOffset.UtcNow;
		d.Activity = s.Activity;
		d.ActivityOther = s.Activity == "other" ? s.ActivityOther : null;
		d.Gender = s.Gender;
		d.ComputerExperience = s.ComputerExperience;
		d.WebFrequency = s.WebFrequency;
		d.IsPublic = s.IsPublic;
		d.AllowExperimentInvitations = s.IsPublic && s.AllowExperimentInvitations;
	}

	internal static async Task AddRole(Account u, string role, UserManager<Account> users, CognitiveLoadDbContext db)
	{
		ValidateRole(role);
		if (!await db.Roles.AnyAsync(x => x.Name == role))
		{
			db.Roles.Add(new IdentityRole<Guid> { Id = Guid.NewGuid(), Name = role,
				NormalizedName = role.ToUpperInvariant() });
			await db.SaveChangesAsync();
		}

		if (!await users.IsInRoleAsync(u, role))
		{
			Check(await users.AddToRoleAsync(u, role));
		}
	}

	#endregion


	#region Приватні методи

	private bool MatchesLinkCondition([System.Diagnostics.CodeAnalysis.NotNullWhen(false)] Account? u, string screen)
	{
		return u is null || screen is not ("complete" or "reset") || (screen == "complete" && u.EmailConfirmed)
			|| (screen == "reset" && !u.EmailConfirmed);
	}

	private static string GetDescription(IdentityError e)
	{
		return e.Description;
	}

	private static bool MatchesValidateNameCondition(AccountInput i)
	{
		return string.IsNullOrWhiteSpace(i.FirstName) || string.IsNullOrWhiteSpace(i.LastName)
			|| i.FirstName.Length > 60 || i.LastName.Length > 60;
	}

	private static bool MatchesValidateCondition(AccountInput i)
	{
		return !new EmailAddressAttribute().IsValid(i.Email) || i.Email.Length > 256
			|| string.IsNullOrWhiteSpace(i.Name) || i.Name.Length > 120;
	}

	private static bool MatchesValidateProfileCondition(ParticipantProfile? p)
	{
		return p is null || p.Age < 18 || p.Age > 120 || !AccountActivities.Values.ContainsKey(p.Activity)
			|| p.ActivityOther?.Length > 120 || (p.Activity == "other"
			&& string.IsNullOrWhiteSpace(p.ActivityOther))
			|| p.Gender is not (null or "female" or "male" or "other" or "undisclosed")
			|| p.ComputerExperience is not (null or "beginner" or "intermediate" or "advanced")
			|| p.WebFrequency is not (null or "rarely" or "weekly" or "daily");
	}

	#endregion
}

public class AccountInput
{
	public string Email { get; set; } = "";
	public string Name { get; set; } = "";
	public string Role { get; set; } = "Administrator";
	public string? FirstName { get; set; }
	public string? LastName { get; set; }
	public string? Password { get; set; }
	public string? CurrentPassword { get; set; }
	public Guid Id { get; set; }
	public string? Token { get; set; }
	public ParticipantProfile? Profile { get; set; }
	public Guid? ExperimentId { get; set; }


	#region Публічні методи

	/// <summary>
	/// Перетворює дані на модель для подальшого використання.
	/// </summary>
	public static AccountInput From(AccountCommand c)
	{
		return new()
		{
			Email = c.Email,
			Name = c.Name,
			Role = c.Role,
			FirstName = c.FirstName,
			LastName = c.LastName,
			Password = c.Password,
			CurrentPassword = c.CurrentPassword,
			Id = c.Id,
			Token = c.Token,
			ExperimentId = c.ExperimentId,
			Profile = c.Profile is null ? null : new ParticipantProfile
			{
				AccountId = c.Profile.AccountId,
				Age = c.Profile.Age,
				AgeUpdatedAt = c.Profile.AgeUpdatedAt,
				Activity = c.Profile.Activity,
				ActivityOther = c.Profile.ActivityOther,
				Gender = c.Profile.Gender,
				ComputerExperience = c.Profile.ComputerExperience,
				WebFrequency = c.Profile.WebFrequency,
				IsPublic = c.Profile.IsPublic,
				AllowExperimentInvitations = c.Profile.AllowExperimentInvitations
			}
		};
	}

	#endregion
}
