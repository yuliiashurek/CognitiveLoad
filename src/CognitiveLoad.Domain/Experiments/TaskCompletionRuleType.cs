namespace CognitiveLoad.Domain.Experiments;

public enum TaskCompletionRuleType : short
{
    Manual = 1,
    Url = 2,
    ElementClick = 3,
    ElementVisible = 4
}

public enum UrlMatchStrategy : short
{
    Exact = 1,
    Contains = 2
}
