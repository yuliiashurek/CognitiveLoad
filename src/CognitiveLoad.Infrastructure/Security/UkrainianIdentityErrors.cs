using Microsoft.AspNetCore.Identity;

namespace CognitiveLoad.Infrastructure.Security;

public class UkrainianIdentityErrors : IdentityErrorDescriber
{

	#region Публічні методи

	/// <summary>
	/// Формує повідомлення про помилку перевірки облікового запису.
	/// </summary>
	public override IdentityError DefaultError()
	{
		return Error("DefaultError", "Не вдалося виконати дію. Повторіть спробу.");
	}

	/// <summary>
	/// Формує повідомлення про помилку перевірки облікового запису.
	/// </summary>
	public override IdentityError ConcurrencyFailure()
	{
		return Error("ConcurrencyFailure", "Дані змінилися в іншій вкладці. Оновіть сторінку та повторіть дію.");
	}

	/// <summary>
	/// Формує повідомлення про помилку перевірки облікового запису.
	/// </summary>
	public override IdentityError PasswordMismatch()
	{
		return Error("PasswordMismatch", "Поточний пароль неправильний.");
	}

	/// <summary>
	/// Формує повідомлення про помилку перевірки облікового запису.
	/// </summary>
	public override IdentityError InvalidToken()
	{
		return Error("InvalidToken", "Посилання недійсне, використане або прострочене.");
	}

	/// <summary>
	/// Формує повідомлення про помилку перевірки облікового запису.
	/// </summary>
	public override IdentityError InvalidEmail(string? email)
	{
		return Error("InvalidEmail", "Вкажіть коректну електронну пошту.");
	}

	/// <summary>
	/// Формує повідомлення про помилку перевірки облікового запису.
	/// </summary>
	public override IdentityError InvalidUserName(string? name)
	{
		return Error("InvalidUserName", "Перевірте електронну пошту.");
	}

	/// <summary>
	/// Формує повідомлення про помилку перевірки облікового запису.
	/// </summary>
	public override IdentityError DuplicateEmail(string email)
	{
		return Error("DuplicateEmail", "Акаунт із цією поштою вже існує. Увійдіть або відновіть пароль.");
	}

	/// <summary>
	/// Формує повідомлення про помилку перевірки облікового запису.
	/// </summary>
	public override IdentityError DuplicateUserName(string name)
	{
		return DuplicateEmail(name);
	}

	/// <summary>
	/// Формує повідомлення про помилку перевірки облікового запису.
	/// </summary>
	public override IdentityError PasswordTooShort(int length)
	{
		return Error("PasswordTooShort", $"Пароль має містити щонайменше {length} символів.");
	}

	/// <summary>
	/// Формує повідомлення про помилку перевірки облікового запису.
	/// </summary>
	public override IdentityError PasswordRequiresNonAlphanumeric()
	{
		return Error("PasswordRequiresNonAlphanumeric", "Додайте до пароля спеціальний символ.");
	}

	/// <summary>
	/// Формує повідомлення про помилку перевірки облікового запису.
	/// </summary>
	public override IdentityError PasswordRequiresDigit()
	{
		return Error("PasswordRequiresDigit", "Додайте до пароля цифру.");
	}

	/// <summary>
	/// Формує повідомлення про помилку перевірки облікового запису.
	/// </summary>
	public override IdentityError PasswordRequiresLower()
	{
		return Error("PasswordRequiresLower", "Додайте до пароля малу літеру.");
	}

	/// <summary>
	/// Формує повідомлення про помилку перевірки облікового запису.
	/// </summary>
	public override IdentityError PasswordRequiresUpper()
	{
		return Error("PasswordRequiresUpper", "Додайте до пароля велику літеру.");
	}

	/// <summary>
	/// Формує повідомлення про помилку перевірки облікового запису.
	/// </summary>
	public override IdentityError UserAlreadyHasPassword()
	{
		return Error("UserAlreadyHasPassword", "Пароль уже встановлено. Увійдіть або відновіть доступ.");
	}

	#endregion


	#region Приватні методи

	static IdentityError Error(string code, string message)
	{
		return new()
		{
			Code = code,
			Description = message
		};
	}

	#endregion
}
