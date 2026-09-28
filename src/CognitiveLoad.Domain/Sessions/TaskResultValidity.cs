namespace CognitiveLoad.Domain.Sessions;

// Null means not evaluated: Pending/InProgress/Abandoned must not be read as failure.
public enum TaskResultValidity : short
{
    Success = 1,
    IncorrectResult = 2
}
