using Microsoft.AspNetCore.Identity;

namespace CognitiveLoad.Infrastructure.Security;

public sealed class UkrainianIdentityErrors : IdentityErrorDescriber
{
	static IdentityError Error(string code, string message) => new() { Code = code, Description = message };
	public override IdentityError DefaultError() => Error("DefaultError", "Не вдалося виконати дію. Повторіть спробу.");
	public override IdentityError ConcurrencyFailure() => Error("ConcurrencyFailure",
		"Дані змінилися в іншій вкладці. Оновіть сторінку та повторіть дію.");
	public override IdentityError PasswordMismatch() => Error("PasswordMismatch", "Поточний пароль неправильний.");
	public override IdentityError InvalidToken() => Error("InvalidToken",
		"Посилання недійсне, використане або прострочене.");
	public override IdentityError InvalidEmail(string? email) => Error("InvalidEmail",
		"Вкажіть коректну електронну пошту.");
	public override IdentityError InvalidUserName(string? name) => Error("InvalidUserName",
		"Перевірте електронну пошту.");
	public override IdentityError DuplicateEmail(string email) => Error("DuplicateEmail",
		"Акаунт із цією поштою вже існує. Увійдіть або відновіть пароль.");
	public override IdentityError DuplicateUserName(string name) => DuplicateEmail(name);
	public override IdentityError PasswordTooShort(int length) => Error("PasswordTooShort",
		$"Пароль має містити щонайменше {length} символів.");
	public override IdentityError PasswordRequiresNonAlphanumeric() => Error("PasswordRequiresNonAlphanumeric",
		"Додайте до пароля спеціальний символ.");
	public override IdentityError PasswordRequiresDigit() => Error("PasswordRequiresDigit", "Додайте до пароля цифру.");
	public override IdentityError PasswordRequiresLower() => Error("PasswordRequiresLower",
		"Додайте до пароля малу літеру.");
	public override IdentityError PasswordRequiresUpper() => Error("PasswordRequiresUpper",
		"Додайте до пароля велику літеру.");
	public override IdentityError UserAlreadyHasPassword() => Error("UserAlreadyHasPassword",
		"Пароль уже встановлено. Увійдіть або відновіть доступ.");
}
