using CognitiveLoad.Application.Models;

namespace CognitiveLoad.Application.Datasets;

public enum DatasetPopulation
{
	All,
	Pilot,
	Main,
	Normal,
	Verification
}

public interface IExperimentDatasetService
{
	/// <summary>
	/// Повертає дані експерименту.
	/// </summary>
	Task<ExperimentDatasetPreview> GetAsync(Guid experimentId, DatasetPopulation population, CancellationToken ct);
	/// <summary>
	/// Експортує набір даних у форматі CSV.
	/// </summary>
	Task<byte[]> ExportCsvAsync(Guid experimentId, DatasetPopulation population, CancellationToken ct,
		Guid[]? executionIds = null);
}
