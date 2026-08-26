using System.ComponentModel.DataAnnotations;

namespace CognitiveLoad.Api.Errors;

internal static class RequestValidator
{
    public static void Validate<T>(T request) where T : class
    {
        var results = new List<ValidationResult>();
        if (Validator.TryValidateObject(request, new ValidationContext(request), results, true))
        {
            return;
        }

        var errors = results
            .SelectMany(result => result.MemberNames.DefaultIfEmpty("request")
                .Select(member => new { Member = member, Message = result.ErrorMessage! }))
            .GroupBy(item => item.Member, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => group.Select(item => item.Message).ToArray(),
                StringComparer.OrdinalIgnoreCase);

        throw new RequestValidationException(errors);
    }
}
