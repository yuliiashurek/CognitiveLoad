using CognitiveLoad.Application.Accounts;
namespace CognitiveLoad.Api.Endpoints;
internal static class OperationResultAdapter
{
    public static IResult ToHttpResult(this OperationResult result) => result.Value is null
        ? Results.StatusCode(result.StatusCode) : Results.Json(result.Value, statusCode:result.StatusCode);
}
