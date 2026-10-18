using CognitiveLoad.Domain.Common;
using CognitiveLoad.Domain.Experiments;
using CognitiveLoad.Domain.Sessions;

namespace CognitiveLoad.Application.Sessions;

public sealed class SessionFactory : ISessionFactory
{
    public Session Create(
        Experiment experiment,
        ExperimentAccessLink accessLink,
        string anonymousCode,
        IReadOnlyList<Guid> interfacePresentationOrder,
        DateTimeOffset startedAt)
    {
        ArgumentNullException.ThrowIfNull(experiment);
        ArgumentNullException.ThrowIfNull(accessLink);
        ArgumentNullException.ThrowIfNull(interfacePresentationOrder);

        if (experiment.Status != ExperimentStatus.Published)
        {
            throw new DomainRuleViolationException(
                "A session can only start for a published experiment.");
        }

        if (accessLink.ExperimentId != experiment.Id
            || experiment.AccessLinks.All(link => link.Id != accessLink.Id))
        {
            throw new DomainRuleViolationException(
                "The access link does not belong to the experiment.");
        }

        if (!accessLink.IsUsableAt(startedAt))
        {
            throw new DomainRuleViolationException("The access link is not active at session start.");
        }

        var distinctIds = interfacePresentationOrder.Distinct().ToArray();
        if (distinctIds.Length != experiment.Interfaces.Count
            || distinctIds.Length != interfacePresentationOrder.Count)
        {
            throw new DomainRuleViolationException(
                "The interface presentation order must contain every experiment interface exactly once.");
        }

        var interfacesById = experiment.Interfaces.ToDictionary(item => item.Id);
        if (distinctIds.Any(id => !interfacesById.ContainsKey(id)))
        {
            throw new DomainRuleViolationException(
                "The presentation order contains an interface from another experiment.");
        }

        var session = Session.Start(accessLink.Id, anonymousCode, startedAt, accessLink.IsVerification);

        for (var index = 0; index < interfacePresentationOrder.Count; index++)
        {
            var experimentInterface = interfacesById[interfacePresentationOrder[index]];
            var taskPlan = experimentInterface.Tasks
                .OrderBy(task => task.DefaultPresentationOrder)
                .Select(task => new TaskPresentation(task.Id, task.DefaultPresentationOrder));

            session.ScheduleInterface(
                experimentInterface.Id,
                index + 1,
                taskPlan);
        }

        return session;
    }
}
