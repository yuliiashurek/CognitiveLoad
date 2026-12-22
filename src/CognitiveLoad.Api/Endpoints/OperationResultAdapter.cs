using CognitiveLoad.Application.Accounts;

namespace CognitiveLoad.Api.Endpoints;

internal static class OperationResultAdapter
{

	#region Публічні методи

	/// <summary>
	/// Перетворює результат операції на HTTP-відповідь.
	/// </summary>
	public static IResult ToHttpResult(this OperationResult result)
	{
		return result.Value is null ? Results.StatusCode(result.StatusCode) : Results.Json(result.Value,
			statusCode: result.StatusCode);
	}

	#endregion
}
