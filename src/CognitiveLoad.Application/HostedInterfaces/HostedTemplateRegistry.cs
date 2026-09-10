namespace CognitiveLoad.Application.HostedInterfaces;

public enum HostedTemplateRenderer
{
    CognitiveLoadDemoV1 = 1
}

public sealed record HostedTemplateDefinition(
    string Key,
    string DisplayName,
    string Version,
    HostedTemplateRenderer Renderer);

public interface IHostedTemplateRegistry
{
    IReadOnlyList<HostedTemplateDefinition> List();

    HostedTemplateDefinition? Find(string key);
}

public sealed class HostedTemplateRegistry : IHostedTemplateRegistry
{
    public const string CognitiveLoadDemoV1Key = "cognitive-load-demo-v1";

    private static readonly HostedTemplateDefinition[] Templates =
    [
        new(
            CognitiveLoadDemoV1Key,
            "CognitiveLoad demo interface",
            "1.0.0",
            HostedTemplateRenderer.CognitiveLoadDemoV1)
    ];

    public IReadOnlyList<HostedTemplateDefinition> List() => Templates;

    public HostedTemplateDefinition? Find(string key) => Templates.SingleOrDefault(
        item => string.Equals(item.Key, key, StringComparison.Ordinal));
}
