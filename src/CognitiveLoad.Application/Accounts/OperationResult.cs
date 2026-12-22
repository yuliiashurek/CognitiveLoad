namespace CognitiveLoad.Application.Accounts;

// Результат операції застосунку. Перетворення на HTTP-відповідь виконує адаптер API.
public sealed record OperationResult(int StatusCode, object? Value = null)
{

	#region Публічні методи

	/// <summary>
	/// Формує результат операції з відповідним статусом.
	/// </summary>
	public static OperationResult Ok(object? value = null)
	{
		return new(200, value);
	}

	/// <summary>
	/// Формує результат операції з відповідним статусом.
	/// </summary>
	public static OperationResult BadRequest(object? value = null)
	{
		return new(400, value);
	}

	/// <summary>
	/// Формує результат операції з відповідним статусом.
	/// </summary>
	public static OperationResult NotFound(object? value = null)
	{
		return new(404, value);
	}

	/// <summary>
	/// Формує результат операції з відповідним статусом.
	/// </summary>
	public static OperationResult Unauthorized()
	{
		return new(401);
	}

	/// <summary>
	/// Формує результат операції з відповідним статусом.
	/// </summary>
	public static OperationResult Forbid()
	{
		return new(403);
	}

	/// <summary>
	/// Формує результат операції з відповідним статусом.
	/// </summary>
	public static OperationResult NoContent()
	{
		return new(204);
	}

	/// <summary>
	/// Формує результат операції з відповідним статусом.
	/// </summary>
	public static OperationResult Json(object value, int statusCode = 200)
	{
		return new(statusCode, value);
	}

	#endregion
}
