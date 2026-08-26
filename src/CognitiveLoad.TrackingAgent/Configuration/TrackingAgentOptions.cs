namespace CognitiveLoad.TrackingAgent.Configuration;

public sealed class TrackingAgentOptions
{
    public const string SectionName = "TrackingAgent";

    public string AgentId { get; init; } = Environment.MachineName;

    public string ApiBaseUrl { get; init; } = "https://localhost:7100";
}
