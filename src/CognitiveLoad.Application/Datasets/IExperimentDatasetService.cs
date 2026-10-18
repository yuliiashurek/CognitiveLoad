using CognitiveLoad.Application.Models;

namespace CognitiveLoad.Application.Datasets;

public enum DatasetPopulation { All, Pilot, Main, Normal, Verification }

public interface IExperimentDatasetService
{
    Task<ExperimentDatasetPreview> GetAsync(Guid experimentId, DatasetPopulation population, CancellationToken ct);
    Task<byte[]> ExportCsvAsync(Guid experimentId, DatasetPopulation population, CancellationToken ct, Guid[]? executionIds = null);
}
