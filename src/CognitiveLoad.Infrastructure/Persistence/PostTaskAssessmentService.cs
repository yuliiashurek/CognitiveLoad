using CognitiveLoad.Application.Common;
using CognitiveLoad.Application.Sessions;
using CognitiveLoad.Domain.Common;
using CognitiveLoad.Domain.Sessions;
using Microsoft.EntityFrameworkCore;

namespace CognitiveLoad.Infrastructure.Persistence;

internal sealed class PostTaskAssessmentService(CognitiveLoadDbContext db, TimeProvider clock)
    : IPostTaskAssessmentService
{
    public async Task<PostTaskWorkloadAssessment> SubmitAsync(Guid sessionId, Guid taskExecutionId,
        SubmitRawNasaTlxCommand command, CancellationToken cancellationToken)
    {
        var session = await db.Sessions.AsNoTracking().SingleOrDefaultAsync(x => x.Id == sessionId, cancellationToken)
            ?? throw new ResourceNotFoundException("Session was not found.");
        if (session.Status != SessionStatus.InProgress)
            throw new DomainRuleViolationException("The Session is no longer accepting assessments.");
        var task = await db.SessionTaskExecutions.AsNoTracking()
            .Where(x => x.Id == taskExecutionId)
            .Join(db.SessionInterfaceExecutions, task => task.SessionInterfaceExecutionId,
                execution => execution.Id, (task, execution) => new { task, execution.SessionId })
            .SingleOrDefaultAsync(x => x.SessionId == sessionId, cancellationToken)
            ?? throw new ResourceNotFoundException("Task execution was not found in this Session.");
        if (task.task.Status != TaskExecutionStatus.Completed)
            throw new DomainRuleViolationException("Raw NASA-TLX is available only after a completed task.");

        var assessment = PostTaskWorkloadAssessment.Create(taskExecutionId,
            command.MentalDemand, command.PhysicalDemand, command.TemporalDemand,
            command.Performance, command.Effort, command.Frustration, clock.GetUtcNow());
        var existing = await db.PostTaskWorkloadAssessments.AsNoTracking()
            .SingleOrDefaultAsync(x => x.SessionTaskExecutionId == taskExecutionId
                && x.AssessmentType == PostTaskWorkloadAssessment.RawNasaTlxType, cancellationToken);
        if (existing is not null)
        {
            if (existing.MentalDemand == assessment.MentalDemand
                && existing.PhysicalDemand == assessment.PhysicalDemand
                && existing.TemporalDemand == assessment.TemporalDemand
                && existing.Performance == assessment.Performance
                && existing.Effort == assessment.Effort
                && existing.Frustration == assessment.Frustration)
                return existing;
            throw new DomainRuleViolationException("This task assessment has already been submitted.");
        }

        db.PostTaskWorkloadAssessments.Add(assessment);
        await db.SaveChangesAsync(cancellationToken);
        return assessment;
    }

    public async Task<IReadOnlySet<Guid>> CompletedTaskIdsAsync(Guid sessionId, CancellationToken cancellationToken) =>
        (await db.PostTaskWorkloadAssessments.AsNoTracking()
            .Where(a => db.SessionTaskExecutions.Any(task => task.Id == a.SessionTaskExecutionId
                && db.SessionInterfaceExecutions.Any(execution => execution.Id == task.SessionInterfaceExecutionId
                    && execution.SessionId == sessionId)))
            .Select(a => a.SessionTaskExecutionId).ToArrayAsync(cancellationToken)).ToHashSet();
}
