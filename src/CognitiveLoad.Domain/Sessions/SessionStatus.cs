namespace CognitiveLoad.Domain.Sessions;

public enum SessionStatus : short
{
    InProgress = 1,
    Completed = 2,
    Abandoned = 3,
    Cancelled = 4
}
