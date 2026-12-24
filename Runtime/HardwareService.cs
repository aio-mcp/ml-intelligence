using System.Globalization;
using AioMcp.MlIntelligence.Sdk.Abstractions;
using AioMcp.MlIntelligence.Sdk.Extensibility;
using AioMcp.MlIntelligence.Sdk.Models;

namespace AioMcp.Plugins.MlIntelligence.Runtime;

internal sealed record HardwareProviderEntry(string ProviderId, string Name, AiResourceSnapshot Snapshot);

internal sealed record HardwareProviderError(string ProviderId, string Name, string ErrorCode, string Error);

internal sealed record HardwareDiscoveryResult
{
    public DateTimeOffset CapturedAt { get; init; } = DateTimeOffset.UtcNow;
    public IReadOnlyList<HardwareProviderEntry> Providers { get; init; } = [];
    public IReadOnlyList<HardwareProviderError> Errors { get; init; } = [];
    public IReadOnlyList<string> Warnings { get; init; } = [];
}

internal sealed record HardwareCheck(string Requirement, double? Required, double? Available, string Status, string Detail);

internal sealed record HardwareAssessment
{
    public bool? LocalSufficient { get; init; }
    public IReadOnlyList<HardwareCheck> Checks { get; init; } = [];
    public IReadOnlyList<string> LimitingFactors { get; init; } = [];
    public IReadOnlyList<string> Unknowns { get; init; } = [];
    public IReadOnlyList<string> Recommendations { get; init; } = [];
    public IReadOnlyList<string> Notes { get; init; } = [];
}

/// <summary>Aggregates registered resource providers and assesses workload fit against discovered hardware.</summary>
internal sealed class HardwareService
{
    public static readonly TimeSpan ProviderTimeout = TimeSpan.FromSeconds(15);

    private readonly IAiExtensionRegistry _registry;
    private readonly LocalHardwareResourceProvider _local = new();
    private readonly IPluginLogger _logger;

    public HardwareService(IAiExtensionRegistry registry, IPluginLogger logger)
    {
        _registry = registry;
        _logger = logger;
    }

    public async Task<HardwareDiscoveryResult> DiscoverAsync(string? projectRootPath, bool refresh, CancellationToken cancellationToken)
    {
        var entries = new List<HardwareProviderEntry>();
        var errors = new List<HardwareProviderError>();
        var warnings = new List<string>();
        var request = new AiResourceDiscoveryRequest { ProjectRootPath = projectRootPath, Refresh = refresh };

        await AddProviderSnapshotAsync(_local, request, entries, errors, warnings, cancellationToken).ConfigureAwait(false);

       // Iterate the registry snapshot; each provider contributes one snapshot or one structured error.
        foreach (var provider in _registry.GetAll<IAiResourceProvider>())
        {
            if (string.Equals(provider.Id, _local.Id, StringComparison.OrdinalIgnoreCase))
            {
                warnings.Add($"Resource provider '{provider.Id}' was skipped because it uses the built-in provider identifier.");
                continue;
            }

            await AddProviderSnapshotAsync(provider, request, entries, errors, warnings, cancellationToken).ConfigureAwait(false);
        }

        return new HardwareDiscoveryResult
        {
            CapturedAt = DateTimeOffset.UtcNow,
            Providers = entries,
            Errors = errors,
            Warnings = warnings
        };
    }

    private async Task AddProviderSnapshotAsync(
        IAiResourceProvider provider,
        AiResourceDiscoveryRequest request,
        List<HardwareProviderEntry> entries,
        List<HardwareProviderError> errors,
        List<string> warnings,
        CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(ProviderTimeout);
        try
        {
            var snapshot = await provider.DiscoverAsync(request, timeout.Token).ConfigureAwait(false);
            if (snapshot is null)
            {
                errors.Add(new HardwareProviderError(provider.Id, provider.Name, AiErrorCodes.ProviderFailed, "The provider returned no snapshot."));
                return;
            }

            if (string.IsNullOrWhiteSpace(snapshot.ProviderId))
            {
                snapshot = snapshot with { ProviderId = provider.Id };
            }

            entries.Add(new HardwareProviderEntry(provider.Id, provider.Name, snapshot));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            errors.Add(new HardwareProviderError(
                provider.Id,
                provider.Name,
                AiErrorCodes.ProviderFailed,
                $"Discovery timed out after {(int)ProviderTimeout.TotalSeconds} seconds."));
            _logger.Warn($"Resource provider '{provider.Id}' timed out during discovery.");
        }
        catch (AiProviderException ex)
        {
            errors.Add(new HardwareProviderError(provider.Id, provider.Name, ex.ErrorCode, ex.Message));
            _logger.Warn($"Resource provider '{provider.Id}' failed during discovery: {ex.Message}");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            errors.Add(new HardwareProviderError(provider.Id, provider.Name, AiErrorCodes.ProviderFailed, ex.Message));
            _logger.Warn($"Resource provider '{provider.Id}' failed during discovery: {ex.Message}");
        }
    }

    /// <summary>Compares stated resource requirements with the discovered hardware inventory.</summary>
    public static HardwareAssessment Assess(
        AiResourceRequirements? requirements,
        HardwareDiscoveryResult discovery,
        IReadOnlyList<IAiDeploymentProvider> deploymentProviders)
    {
        var checks = new List<HardwareCheck>();
        var limitingFactors = new List<string>();
        var unknowns = new List<string>();
        var recommendations = new List<string>();
        var notes = new List<string>();
        var snapshots = discovery.Providers.Select(entry => entry.Snapshot).ToList();

        var cpuSnapshot = snapshots.FirstOrDefault(snapshot => snapshot.Cpu is not null);
        var memorySnapshot = snapshots.FirstOrDefault(snapshot => snapshot.Memory?.TotalBytes is > 0);
        var storageSnapshot = snapshots.FirstOrDefault(snapshot => snapshot.Storage?.AvailableBytes is not null);
        var completeGpuInventory = snapshots.Any(snapshot => snapshot.Capabilities.Contains(AiResourceCapabilities.GpuInventory, StringComparer.OrdinalIgnoreCase));
        var gpus = snapshots.SelectMany(snapshot => snapshot.Gpus).ToList();
        var backends = snapshots
            .SelectMany(snapshot => snapshot.AccelerationBackends)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (requirements is not null)
        {
            if (requirements.CpuCores is > 0)
            {
                var available = cpuSnapshot?.Cpu?.LogicalCores;
                var status = available is null ? "unknown" : available >= requirements.CpuCores ? "satisfied" : "unsatisfied";
                checks.Add(new HardwareCheck("cpuCores", requirements.CpuCores, available, status,
                    available is null
                        ? "No registered resource provider reported CPU core count."
                        : $"{available} logical CPU cores discovered; {requirements.CpuCores} required."));
            }

            if (requirements.MemoryBytes is > 0)
            {
                var total = memorySnapshot?.Memory?.TotalBytes;
                var status = total is null ? "unknown" : total >= requirements.MemoryBytes ? "satisfied" : "unsatisfied";
                var availableNote = memorySnapshot?.Memory?.AvailableBytes is long free
                    ? $" (approximately {FormatBytes(free)} currently available)"
                    : "";
                checks.Add(new HardwareCheck("memoryBytes", requirements.MemoryBytes, total, status,
                    total is null
                        ? "No registered resource provider reported system memory."
                        : $"{FormatBytes(total.Value)} total memory discovered{availableNote}; {FormatBytes(requirements.MemoryBytes.Value)} required."));
            }

            if (requirements.GpuCount is > 0)
            {
                if (completeGpuInventory)
                {
                    var count = gpus.Count;
                    var status = count >= requirements.GpuCount ? "satisfied" : "unsatisfied";
                    checks.Add(new HardwareCheck("gpuCount", requirements.GpuCount, count, status,
                        $"{count} accelerator device(s) reported by registered resource providers; {requirements.GpuCount} required."));
                }
                else
                {
                    checks.Add(new HardwareCheck("gpuCount", requirements.GpuCount, null, "unknown",
                        "No registered resource provider reports a complete GPU inventory, so GPU count cannot be confirmed."));
                }
            }

            if (requirements.GpuMemoryBytes is > 0)
            {
                if (!completeGpuInventory)
                {
                    checks.Add(new HardwareCheck("gpuMemoryBytes", requirements.GpuMemoryBytes, null, "unknown",
                        "GPU memory cannot be confirmed because no registered resource provider reports a complete GPU inventory."));
                }
                else if (gpus.Count == 0)
                {
                    checks.Add(new HardwareCheck("gpuMemoryBytes", requirements.GpuMemoryBytes, 0, "unsatisfied",
                        "No accelerator devices were reported; per-device GPU memory requirement cannot be met."));
                }
                else
                {
                    var known = gpus.Where(gpu => gpu.MemoryTotalBytes is > 0).Select(gpu => gpu.MemoryTotalBytes!.Value).ToList();
                    if (known.Count == 0)
                    {
                        checks.Add(new HardwareCheck("gpuMemoryBytes", requirements.GpuMemoryBytes, null, "unknown",
                            "Accelerator devices were reported without memory capacity."));
                    }
                    else
                    {
                        var max = known.Max();
                        var status = max >= requirements.GpuMemoryBytes ? "satisfied" : "unsatisfied";
                        checks.Add(new HardwareCheck("gpuMemoryBytes", requirements.GpuMemoryBytes, max, status,
                            $"Largest reported device has {FormatBytes(max)}; {FormatBytes(requirements.GpuMemoryBytes.Value)} required per device."));
                    }
                }
            }

            if (requirements.DiskBytes is > 0)
            {
                var available = storageSnapshot?.Storage?.AvailableBytes;
                var status = available is null ? "unknown" : available >= requirements.DiskBytes ? "satisfied" : "unsatisfied";
                checks.Add(new HardwareCheck("diskBytes", requirements.DiskBytes, available, status,
                    available is null
                        ? "No registered resource provider reported free storage."
                        : $"{FormatBytes(available.Value)} free storage discovered; {FormatBytes(requirements.DiskBytes.Value)} required."));
            }

            var requiredBackends = requirements.AcceleratorBackends
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (requiredBackends.Count > 0)
            {
                foreach (var backend in requiredBackends)
                {
                    if (backends.Contains(backend, StringComparer.OrdinalIgnoreCase))
                    {
                        checks.Add(new HardwareCheck($"acceleratorBackend:{backend}", null, null, "satisfied",
                            $"Acceleration backend '{backend}' is reported as available."));
                    }
                    else if (!string.Equals(backend, "cpu", StringComparison.OrdinalIgnoreCase) && !completeGpuInventory)
                    {
                        checks.Add(new HardwareCheck($"acceleratorBackend:{backend}", null, null, "unknown",
                            $"Acceleration backend '{backend}' is not reported by any registered resource provider (reported: {string.Join(", ", backends)}). GPU capability cannot be confirmed without an accelerator resource provider."));
                    }
                    else
                    {
                        checks.Add(new HardwareCheck($"acceleratorBackend:{backend}", null, null, "unsatisfied",
                            $"Acceleration backend '{backend}' is not available on the discovered resources (reported: {string.Join(", ", backends)})."));
                    }
                }
            }
        }

        foreach (var check in checks.Where(item => item.Status == "unsatisfied"))
        {
            limitingFactors.Add($"{check.Requirement}: {check.Detail}");
        }

        foreach (var check in checks.Where(item => item.Status == "unknown"))
        {
            unknowns.Add($"{check.Requirement}: {check.Detail}");
        }

        bool? localSufficient;
        if (checks.Count == 0)
        {
            localSufficient = null;
        }
        else if (checks.Any(item => item.Status == "unsatisfied"))
        {
            localSufficient = false;
        }
        else if (checks.Any(item => item.Status == "unknown"))
        {
            localSufficient = null;
        }
        else
        {
            localSufficient = true;
        }

        foreach (var check in checks.Where(item => item.Status == "unsatisfied"))
        {
            switch (check.Requirement)
            {
                case "cpuCores":
                    recommendations.Add("Local CPU cores are below the requirement. Reduce per-run parallelism or move the workload to a machine with more cores.");
                    break;
                case "memoryBytes":
                    recommendations.Add("Local memory is below the requirement. Reduce batch size, sequence length or model size, or use a machine with more memory.");
                    break;
                case "gpuCount":
                case "gpuMemoryBytes":
                    recommendations.Add("Local accelerator capacity does not satisfy the requirement. Reduce model or batch size, or use a remote GPU environment through a deployment/training integration.");
                    break;
                case "diskBytes":
                    recommendations.Add("Free disk space or move datasets, checkpoints and artifacts to a larger volume before starting.");
                    break;
                default:
                    if (check.Requirement.StartsWith("acceleratorBackend:", StringComparison.Ordinal))
                    {
                        recommendations.Add($"Required acceleration backend is unavailable: {check.Detail}");
                    }

                    break;
            }
        }

        if (checks.Any(item => item.Status == "unknown"))
        {
            recommendations.Add(
                "Some requirements could not be confirmed from discovered data. Install a specialist resource provider that reports GPU inventory and accelerator backends before assuming local hardware is sufficient.");
        }

        if (localSufficient == true)
        {
            recommendations.Add("Discovered hardware satisfies every stated requirement. External infrastructure is not required for these requirements, though total training time still depends on model and dataset size.");
        }
        else if (localSufficient == false)
        {
            recommendations.Add("Local hardware does not satisfy every stated requirement. Plan to reduce the workload or move training/inference to an environment that matches the requirement.");
        }

        if (deploymentProviders.Count == 0)
        {
            notes.Add("No deployment providers are currently registered. Guidance uses discovered hardware only; install a deployment integration before provisioning external infrastructure.");
        }
        else
        {
            notes.Add($"Registered deployment providers: {string.Join(", ", deploymentProviders.Select(provider => $"{provider.Id} ({string.Join(", ", provider.Targets)})"))}.");
        }

        notes.Add("No training-time or cost estimate is fabricated. Run a small pilot to measure throughput on the target hardware before committing to a long job.");

        if (requirements is null)
        {
            notes.Add("No resource requirements were supplied, so no fit assessment was performed.");
        }

        return new HardwareAssessment
        {
            LocalSufficient = localSufficient,
            Checks = checks,
            LimitingFactors = limitingFactors,
            Unknowns = unknowns,
            Recommendations = recommendations,
            Notes = notes
        };
    }

    private static string FormatBytes(long bytes)
    {
        string[] units = ["B", "KiB", "MiB", "GiB", "TiB"];
        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return value.ToString("0.##", CultureInfo.InvariantCulture) + " " + units[unit];
    }
}
