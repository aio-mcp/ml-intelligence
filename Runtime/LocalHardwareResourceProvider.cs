using System.Runtime.InteropServices;
using AioMcp.MlIntelligence.Sdk.Abstractions;
using AioMcp.MlIntelligence.Sdk.Models;

namespace AioMcp.Plugins.MlIntelligence.Runtime;

/// <summary>
/// Built-in managed-only resource provider. Reports CPU, system memory and storage without
/// running external processes. GPU inventory is intentionally left to specialist providers.
/// </summary>
internal sealed class LocalHardwareResourceProvider : IAiResourceProvider
{
    public const string ProviderIdentifier = "aio.ml-intelligence.local-hardware";

    public string Id => ProviderIdentifier;

    public string Name => "Local hardware (built-in)";

    public string Description => "Managed-only discovery of local CPU, memory and storage. Does not enumerate GPUs or run external tools.";

    public string Version => "1.0.0";

    public IReadOnlyList<string> ResourceKinds => ["hardware"];

    public Task<AiResourceSnapshot> DiscoverAsync(AiResourceDiscoveryRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var warnings = new List<string>();
        var capabilities = new List<string> { AiResourceCapabilities.Cpu };

        var cpu = new AiCpuInfo
        {
            Architecture = RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant(),
            LogicalCores = Environment.ProcessorCount,
            OperatingSystem = RuntimeInformation.OSDescription,
            RuntimeVersion = RuntimeInformation.FrameworkDescription
        };

        AiMemoryInfo? memory = null;
        try
        {
            var gcInfo = GC.GetGCMemoryInfo();
            var total = gcInfo.TotalAvailableMemoryBytes;
            if (total > 0)
            {
                long? available = gcInfo.MemoryLoadBytes >= 0 && gcInfo.MemoryLoadBytes <= total
                    ? total - gcInfo.MemoryLoadBytes
                    : null;
                memory = new AiMemoryInfo { TotalBytes = total, AvailableBytes = available };
                capabilities.Add(AiResourceCapabilities.Memory);
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            warnings.Add($"Memory information could not be read: {ex.Message}");
        }

        AiStorageInfo? storage = null;
        try
        {
            var probePath = !string.IsNullOrWhiteSpace(request.ProjectRootPath) && Directory.Exists(request.ProjectRootPath)
                ? request.ProjectRootPath!
                : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var volumeRoot = Path.GetPathRoot(Path.GetFullPath(probePath));
            if (!string.IsNullOrWhiteSpace(volumeRoot))
            {
                var drive = new DriveInfo(volumeRoot);
                if (drive.IsReady)
                {
                    storage = new AiStorageInfo
                    {
                        Path = volumeRoot,
                        TotalBytes = drive.TotalSize,
                        AvailableBytes = drive.AvailableFreeSpace
                    };
                    capabilities.Add(AiResourceCapabilities.Storage);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            warnings.Add($"Storage information could not be read: {ex.Message}");
        }

        warnings.Add(
            "Built-in local discovery reports CPU, memory and storage only. GPU inventory and accelerator backends are not probed; " +
            "register a specialist resource provider for accelerator discovery.");

        return Task.FromResult(new AiResourceSnapshot
        {
            ProviderId = Id,
            CapturedAt = DateTimeOffset.UtcNow,
            MachineName = Environment.MachineName,
            OperatingSystem = RuntimeInformation.OSDescription,
            Cpu = cpu,
            Memory = memory,
            Storage = storage,
            Gpus = [],
            AccelerationBackends = ["cpu"],
            Capabilities = capabilities,
            Warnings = warnings
        });
    }
}
