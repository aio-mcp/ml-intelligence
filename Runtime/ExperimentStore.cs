using System.Text.Json;
using AioMcp.MlIntelligence.Sdk.Models;

namespace AioMcp.Plugins.MlIntelligence.Runtime;

/// <summary>Persists one JSON file per experiment under <c>.aio-ai/experiments/</c>.</summary>
internal sealed class ExperimentStore
{
    private readonly KeyedLock _locks = new();

    public async Task<AiExperimentRecord> LoadAsync(AiProjectPaths paths, string experimentId, CancellationToken cancellationToken)
    {
        AiIdentifiers.RequireSafeId(experimentId, "experimentId");
        using var lease = await _locks.AcquireAsync(paths.ExperimentFile(experimentId), cancellationToken).ConfigureAwait(false);
        return await LoadUnlockedAsync(paths, experimentId, cancellationToken).ConfigureAwait(false);
    }

    public async Task<AiExperimentRecord?> TryLoadAsync(AiProjectPaths paths, string experimentId, CancellationToken cancellationToken)
    {
        if (!AiIdentifiers.IsSafeId(experimentId))
        {
            return null;
        }

        using var lease = await _locks.AcquireAsync(paths.ExperimentFile(experimentId), cancellationToken).ConfigureAwait(false);
        return await AtomicFile.ReadJsonAsync<AiExperimentRecord>(paths.ExperimentFile(experimentId), cancellationToken).ConfigureAwait(false);
    }

    public async Task SaveAsync(AiProjectPaths paths, AiExperimentRecord experiment, CancellationToken cancellationToken)
    {
        AiIdentifiers.RequireSafeId(experiment.Id, "experimentId");
        using var lease = await _locks.AcquireAsync(paths.ExperimentFile(experiment.Id), cancellationToken).ConfigureAwait(false);
        await AtomicFile.WriteJsonAsync(paths.ExperimentFile(experiment.Id), experiment, cancellationToken).ConfigureAwait(false);
    }

    public async Task<AiExperimentRecord> UpdateAsync(
        AiProjectPaths paths,
        string experimentId,
        Func<AiExperimentRecord, AiExperimentRecord> update,
        CancellationToken cancellationToken)
    {
        AiIdentifiers.RequireSafeId(experimentId, "experimentId");
        using var lease = await _locks.AcquireAsync(paths.ExperimentFile(experimentId), cancellationToken).ConfigureAwait(false);
        var existing = await LoadUnlockedAsync(paths, experimentId, cancellationToken).ConfigureAwait(false);
        var updated = update(existing) with { UpdatedAt = DateTimeOffset.UtcNow };
        await AtomicFile.WriteJsonAsync(paths.ExperimentFile(experimentId), updated, cancellationToken).ConfigureAwait(false);
        return updated;
    }

    public async Task<IReadOnlyList<AiExperimentRecord>> ListAsync(AiProjectPaths paths, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(paths.ExperimentsDirectory))
        {
            return [];
        }

        var results = new List<AiExperimentRecord>();
        foreach (var file in Directory.EnumerateFiles(paths.ExperimentsDirectory, "*.json", SearchOption.TopDirectoryOnly))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var record = JsonSerializer.Deserialize<AiExperimentRecord>(await File.ReadAllTextAsync(file, cancellationToken).ConfigureAwait(false), AioJson.Options);
                if (record is not null && !string.IsNullOrWhiteSpace(record.Id))
                {
                    results.Add(record);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                // Skip unreadable experiment files rather than failing the listing.
            }
        }

        return results.OrderByDescending(item => item.CreatedAt).ToList();
    }

    private async Task<AiExperimentRecord> LoadUnlockedAsync(AiProjectPaths paths, string experimentId, CancellationToken cancellationToken)
    {
        var record = await AtomicFile.ReadJsonAsync<AiExperimentRecord>(paths.ExperimentFile(experimentId), cancellationToken).ConfigureAwait(false);
        if (record is null)
        {
            throw new AiCapabilityException(
                AiErrorCodes.ExperimentNotFound,
                $"Experiment '{experimentId}' was not found in project '{paths.RelativePath}'. Use ai.experiment.list to see available experiments.");
        }

        return record;
    }
}
