namespace CognitiveLoad.Domain.Sessions;

public enum TaskExecutionStatus : short
{
    Pending = 1,
    InProgress = 2,
    Completed = 3,
    Failed = 4,
    Skipped = 5
}
