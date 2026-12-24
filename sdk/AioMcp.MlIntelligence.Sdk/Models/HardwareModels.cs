namespace AioMcp.MlIntelligence.Sdk.Models;

/// <summary>Capability names a resource snapshot may declare.</summary>
public static class AiResourceCapabilities
{
    /// <summary>CPU information was discovered.</summary>
    public const string Cpu = "cpu";

    /// <summary>System memory information was discovered.</summary>
    public const string Memory = "memory";

    /// <summary>Storage information was discovered.</summary>
    public const string Storage = "storage";

    /// <summary>The snapshot contains a complete accelerator (GPU) inventory.</summary>
    public const string GpuInventory = "gpu-inventory";

    /// <summary>Accelerator or device memory information was discovered.</summary>
    public const string GpuMemory = "gpu-memory";
}

/// <summary>CPU and operating-system information.</summary>
public sealed record AiCpuInfo
{
    /// <summary>Gets the processor architecture, such as <c>arm64</c> or <c>x64</c>.</summary>
    public string Architecture { get; init; } = "";

    /// <summary>Gets the number of logical processor cores available to the process.</summary>
    public int LogicalCores { get; init; }

    /// <summary>Gets the operating-system description.</summary>
    public string? OperatingSystem { get; init; }

    /// <summary>Gets the runtime version hosting the process.</summary>
    public string? RuntimeVersion { get; init; }
}

/// <summary>System memory information.</summary>
public sealed record AiMemoryInfo
{
    /// <summary>Gets total system memory available to the process, in bytes, when known.</summary>
    public long? TotalBytes { get; init; }

    /// <summary>Gets an estimate of currently available memory, in bytes, when known.</summary>
    public long? AvailableBytes { get; init; }
}

/// <summary>Storage information for a volume relevant to the project.</summary>
public sealed record AiStorageInfo
{
    /// <summary>Gets the path or volume inspected.</summary>
    public string? Path { get; init; }

    /// <summary>Gets total volume size in bytes, when known.</summary>
    public long? TotalBytes { get; init; }

    /// <summary>Gets available free space in bytes, when known.</summary>
    public long? AvailableBytes { get; init; }
}

/// <summary>Information about one accelerator device reported by a resource provider.</summary>
public sealed record AiGpuInfo
{
    /// <summary>Gets the zero-based device index, when known.</summary>
    public int? Index { get; init; }

    /// <summary>Gets the provider- or driver-specific device identifier, when known.</summary>
    public string? Id { get; init; }

    /// <summary>Gets the device vendor, such as <c>NVIDIA</c> or <c>Apple</c>.</summary>
    public string? Vendor { get; init; }

    /// <summary>Gets the device model name, when known.</summary>
    public string? Model { get; init; }

    /// <summary>Gets the driver or runtime version, when known.</summary>
    public string? DriverVersion { get; init; }

    /// <summary>Gets total device memory in bytes, when known.</summary>
    public long? MemoryTotalBytes { get; init; }

    /// <summary>Gets available device memory in bytes, when known.</summary>
    public long? MemoryAvailableBytes { get; init; }

    /// <summary>Gets the acceleration backend this device supports, such as <c>cuda</c>, <c>rocm</c> or <c>metal</c>.</summary>
    public string? AccelerationBackend { get; init; }
}

/// <summary>
/// A snapshot of compute resources discovered by one resource provider.
/// </summary>
/// <remarks>
/// Resource providers may cover local hardware, accelerators, remote clusters, containers or other
/// compute. Each provider decides what it can observe and declares supported data under
/// <see cref="Capabilities"/>; unknown data stays absent rather than being guessed.
/// </remarks>
public sealed record AiResourceSnapshot
{
    /// <summary>Gets the identifier of the provider that produced the snapshot.</summary>
    public required string ProviderId { get; init; }

    /// <summary>Gets the UTC timestamp when discovery ran.</summary>
    public DateTimeOffset CapturedAt { get; init; } = DateTimeOffset.UtcNow;

    /// <summary>Gets the machine or cluster name, when known.</summary>
    public string? MachineName { get; init; }

    /// <summary>Gets the operating-system description, when known.</summary>
    public string? OperatingSystem { get; init; }

    /// <summary>Gets CPU information, when discovered.</summary>
    public AiCpuInfo? Cpu { get; init; }

    /// <summary>Gets system memory information, when discovered.</summary>
    public AiMemoryInfo? Memory { get; init; }

    /// <summary>Gets storage information, when discovered.</summary>
    public AiStorageInfo? Storage { get; init; }

    /// <summary>Gets accelerator devices reported by the provider. Empty when none were found or inventory is unavailable.</summary>
    public IReadOnlyList<AiGpuInfo> Gpus { get; init; } = [];

    /// <summary>Gets acceleration backends available through this provider, such as <c>cpu</c>, <c>cuda</c> or <c>metal</c>.</summary>
    public IReadOnlyList<string> AccelerationBackends { get; init; } = [];

    /// <summary>Gets the kinds of resource data this snapshot contains; see <see cref="AiResourceCapabilities"/>.</summary>
    public IReadOnlyList<string> Capabilities { get; init; } = [];

    /// <summary>Gets provider-specific capability details.</summary>
    public IReadOnlyDictionary<string, JsonElement> Metadata { get; init; } = new Dictionary<string, JsonElement>();

    /// <summary>Gets non-fatal warnings about the discovery, such as unavailable probes.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];
}

/// <summary>Request passed to resource providers during discovery.</summary>
public sealed record AiResourceDiscoveryRequest
{
    /// <summary>Gets the AI project root path to inspect for volume space, when a project is in scope.</summary>
    public string? ProjectRootPath { get; init; }

    /// <summary>Gets a value indicating whether providers should refresh cached data rather than return cached values.</summary>
    public bool Refresh { get; init; }
}
