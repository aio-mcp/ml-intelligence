using AioMcp.MlIntelligence.Sdk.Models;

namespace AioMcp.Plugins.MlIntelligence.Runtime;

/// <summary>Persists dataset records in <c>.aio-ai/datasets/index.json</c>.</summary>
internal sealed class DatasetStore
{
    private readonly KeyedLock _locks = new();

    public async Task<IReadOnlyList<AiDatasetRecord>> ListAsync(AiProjectPaths paths, CancellationToken cancellationToken)
    {
        using var lease = await _locks.AcquireAsync(paths.DatasetsIndexFile, cancellationToken).ConfigureAwait(false);
        return await LoadUnlockedAsync(paths, cancellationToken).ConfigureAwait(false);
    }

    public async Task<AiDatasetRecord?> FindAsync(AiProjectPaths paths, string datasetId, CancellationToken cancellationToken)
    {
        var all = await ListAsync(paths, cancellationToken).ConfigureAwait(false);
        return all.FirstOrDefault(item => string.Equals(item.Id, datasetId, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Runs a mutation against the dataset list under an exclusive lock and saves the result.</summary>
    public async Task<T> UpdateAsync<T>(AiProjectPaths paths, Func<List<AiDatasetRecord>, T> mutate, CancellationToken cancellationToken)
    {
        using var lease = await _locks.AcquireAsync(paths.DatasetsIndexFile, cancellationToken).ConfigureAwait(false);
        var datasets = await LoadUnlockedAsync(paths, cancellationToken).ConfigureAwait(false);
        var result = mutate(datasets);
        await AtomicFile.WriteJsonAsync(paths.DatasetsIndexFile, new DatasetIndex { Datasets = datasets }, cancellationToken).ConfigureAwait(false);
        return result;
    }

    private static async Task<List<AiDatasetRecord>> LoadUnlockedAsync(AiProjectPaths paths, CancellationToken cancellationToken)
    {
        var index = await AtomicFile.ReadJsonAsync<DatasetIndex>(paths.DatasetsIndexFile, cancellationToken).ConfigureAwait(false);
        return index?.Datasets ?? [];
    }

    private sealed class DatasetIndex
    {
        public List<AiDatasetRecord> Datasets { get; set; } = [];
    }
}
