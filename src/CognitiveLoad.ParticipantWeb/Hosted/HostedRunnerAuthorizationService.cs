using CognitiveLoad.Application.HostedInterfaces;
using CognitiveLoad.Application.Sessions;
using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Domain.Sessions;

namespace CognitiveLoad.ParticipantWeb.Hosted;

public enum HostedRunnerFailure
{
    Unauthorized,
    NotFound,
    WrongDeliveryMode,
    ExecutionUnavailable,
    UnsupportedTemplate
}

public sealed record HostedRunnerAuthorizationResult(
    HostedRunnerFailure? Failure,
    SessionInterfaceExecutionView? Execution,
    HostedTemplateDefinition? Template)
{
    public bool IsSuccess => Failure is null;
}

public sealed class HostedRunnerAuthorizationService(
    HostedSessionTicketService tickets,
    IHostedSessionApiClient sessions,
    IHostedTemplateRegistry templates)
{
    public async Task<HostedRunnerAuthorizationResult> AuthorizeAsync(
        HttpContext context,
        Guid executionId,
        CancellationToken cancellationToken)
    {
        var ticket = tickets.Unprotect(context.Request.Cookies[HostedSessionTicketService.CookieName]);
        if (ticket is null)
            return new(HostedRunnerFailure.Unauthorized, null, null);

        SessionPlanView plan;
        try
        {
            plan = await sessions.GetPlanAsync(ticket, cancellationToken);
        }
        catch (HostedSessionApiException exception) when (
            exception.StatusCode is System.Net.HttpStatusCode.Unauthorized
                or System.Net.HttpStatusCode.Forbidden)
        {
            return new(HostedRunnerFailure.Unauthorized, null, null);
        }

        var execution = plan.Interfaces.SingleOrDefault(item => item.ExecutionId == executionId);
        if (execution is null)
            return new(HostedRunnerFailure.NotFound, null, null);
        if (execution.DeliveryMode != InterfaceDeliveryMode.Hosted)
            return new(HostedRunnerFailure.WrongDeliveryMode, execution, null);
        if (execution.Status is not (InterfaceExecutionStatus.Pending or InterfaceExecutionStatus.InProgress))
            return new(HostedRunnerFailure.ExecutionUnavailable, execution, null);

        var template = execution.HostedTemplateKey is null
            ? null
            : templates.Find(execution.HostedTemplateKey);
        return template is null
            ? new(HostedRunnerFailure.UnsupportedTemplate, execution, null)
            : new(null, execution, template);
    }
}
