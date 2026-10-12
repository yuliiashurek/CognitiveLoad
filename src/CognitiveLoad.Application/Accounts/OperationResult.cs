namespace CognitiveLoad.Application.Accounts;
// An application operation outcome; HTTP rendering belongs to the API adapter.
public sealed record OperationResult(int StatusCode, object? Value = null)
{
    public static OperationResult Ok(object? value = null) => new(200, value);
    public static OperationResult BadRequest(object? value = null) => new(400, value);
    public static OperationResult NotFound(object? value = null) => new(404, value);
    public static OperationResult Unauthorized() => new(401);
    public static OperationResult Forbid() => new(403);
    public static OperationResult NoContent() => new(204);
    public static OperationResult Json(object value, int statusCode = 200) => new(statusCode, value);
}
