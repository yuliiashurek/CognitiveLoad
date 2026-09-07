using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CognitiveLoad.ParticipantWeb.Pages;

public sealed class JoinModel(IConfiguration configuration) : PageModel
{
    public string ApiBaseUrl { get; private set; } = string.Empty;

    public string ExtensionId { get; private set; } = string.Empty;

    public void OnGet()
    {
        ApiBaseUrl = configuration["Api:BaseUrl"]?.TrimEnd('/')
            ?? throw new InvalidOperationException("Api:BaseUrl is not configured.");
        ExtensionId = configuration["Extension:Id"] ?? string.Empty;
    }
}
