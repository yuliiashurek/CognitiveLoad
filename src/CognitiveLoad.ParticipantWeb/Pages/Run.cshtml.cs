using CognitiveLoad.Application.HostedInterfaces;
using CognitiveLoad.ParticipantWeb.Hosted;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CognitiveLoad.ParticipantWeb.Pages;

public sealed class RunModel(
    IConfiguration configuration,
    HostedRunnerAuthorizationService authorization) : PageModel
{
    public string ApiBaseUrl { get; private set; } = string.Empty;
    public string InterfaceName { get; private set; } = string.Empty;
    public string TaskTitle { get; private set; } = string.Empty;
    public string TaskInstructions { get; private set; } = string.Empty;
    public HostedTemplateRenderer? Renderer { get; private set; }
    public string? ErrorMessage { get; private set; }

    [BindProperty(SupportsGet = true)]
    public Guid SessionInterfaceExecutionId { get; set; }

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        if (SessionInterfaceExecutionId == Guid.Empty)
            return NotFound();

        var result = await authorization.AuthorizeAsync(
            HttpContext,
            SessionInterfaceExecutionId,
            cancellationToken);
        if (!result.IsSuccess)
        {
            Response.StatusCode = result.Failure switch
            {
                HostedRunnerFailure.Unauthorized => StatusCodes.Status401Unauthorized,
                HostedRunnerFailure.NotFound => StatusCodes.Status404NotFound,
                HostedRunnerFailure.WrongDeliveryMode => StatusCodes.Status409Conflict,
                HostedRunnerFailure.ExecutionUnavailable => StatusCodes.Status409Conflict,
                HostedRunnerFailure.UnsupportedTemplate => StatusCodes.Status422UnprocessableEntity,
                _ => StatusCodes.Status400BadRequest
            };
            ErrorMessage = result.Failure switch
            {
                HostedRunnerFailure.Unauthorized => "Потрібна активна сесія учасника. Поверніться за посиланням дослідження.",
                HostedRunnerFailure.NotFound => "Це завдання не належить до поточної сесії.",
                HostedRunnerFailure.WrongDeliveryMode => "Це завдання відкривається на зовнішньому сайті.",
                HostedRunnerFailure.ExecutionUnavailable => "Це завдання вже завершене або більше недоступне.",
                HostedRunnerFailure.UnsupportedTemplate => "Шаблон тестового інтерфейсу зараз недоступний.",
                _ => "Не вдалося відкрити тестовий інтерфейс."
            };
            return Page();
        }

        if (result.Execution!.Tasks.SingleOrDefault() is { Status: CognitiveLoad.Domain.Sessions.TaskExecutionStatus.Completed,
            AssessmentCompleted: false } completedTask)
        {
            var ticketService = HttpContext.RequestServices.GetRequiredService<HostedSessionTicketService>();
            var ticket = ticketService.Unprotect(Request.Cookies[HostedSessionTicketService.CookieName]);
            if (ticket is not null)
            {
                var plan = await HttpContext.RequestServices.GetRequiredService<IHostedSessionApiClient>()
                    .GetPlanAsync(ticket, cancellationToken);
                if (plan.RequiresPostTaskAssessment)
                    return Redirect($"/assessment/{completedTask.ExecutionId:D}");
            }
        }

        ApiBaseUrl = configuration["Api:BaseUrl"]?.TrimEnd('/')
            ?? throw new InvalidOperationException("Api:BaseUrl is not configured.");
        InterfaceName = result.Execution!.Name;
        var task = result.Execution.Tasks.OrderBy(x => x.PresentationOrder).FirstOrDefault();
        TaskTitle = task?.Title ?? result.Execution.Name;
        TaskInstructions = task?.Instructions ?? string.Empty;
        Renderer = result.Template!.Renderer;
        return Page();
    }
}
