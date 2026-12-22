namespace CognitiveLoad.Application.HostedInterfaces;

public enum HostedTemplateRenderer
{
	CognitiveLoadDemoV1 = 1,
	MetricVerificationV1 = 2,
	RequestProcessingBV1 = 3,
	RequestProcessingAV1 = 4,
	SurveyBuilderAV1 = 5,
	SurveyBuilderBV1 = 6
}

public sealed record HostedTemplateDefinition(string Key, string DisplayName, string Version,
	HostedTemplateRenderer Renderer);
public interface IHostedTemplateRegistry
{
	/// <summary>
	/// Повертає дані поточного компонента.
	/// </summary>
	IReadOnlyList<HostedTemplateDefinition> List();
	/// <summary>
	/// Повертає дані поточного компонента.
	/// </summary>
	HostedTemplateDefinition? Find(string key);
}

public class HostedTemplateRegistry : IHostedTemplateRegistry
{
	public const string CognitiveLoadDemoV1Key = "cognitive-load-demo-v1";
	public const string MetricVerificationV1Key = "metric-verification-v1";
	public const string RequestProcessingBV1Key = "request-processing-b-v1";
	public const string RequestProcessingAV1Key = "request-processing-a-v1";
	private static readonly HostedTemplateDefinition[] Templates = [new(CognitiveLoadDemoV1Key,
		"CognitiveLoad demo interface", "1.0.0", HostedTemplateRenderer.CognitiveLoadDemoV1),
			new(MetricVerificationV1Key,
		"Перевірка розрахунку метрик обробка заявки", "1.0.0", HostedTemplateRenderer.MetricVerificationV1),
			new(RequestProcessingBV1Key,
		"Інтерфейс 2", "1.0.0", HostedTemplateRenderer.RequestProcessingBV1), new(RequestProcessingAV1Key,
		"Інтерфейс 1", "1.0.0", HostedTemplateRenderer.RequestProcessingAV1), new(SurveyReferenceProtocol.VariantAKey,
		"Конструктор анкет - інтерфейс 1", "1.0.0", HostedTemplateRenderer.SurveyBuilderAV1),
			new(SurveyReferenceProtocol.VariantBKey,
		"Конструктор анкет - інтерфейс 2", "1.0.0", HostedTemplateRenderer.SurveyBuilderBV1)];

	#region Публічні методи

	/// <summary>
	/// Повертає дані поточного компонента.
	/// </summary>
	public IReadOnlyList<HostedTemplateDefinition> List()
	{
		return Templates;
	}

	/// <summary>
	/// Повертає дані поточного компонента.
	/// </summary>
	public HostedTemplateDefinition? Find(string key)
	{
		return Templates.SingleOrDefault(item => string.Equals(item.Key, key, StringComparison.Ordinal));
	}

	#endregion
}
