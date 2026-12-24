namespace AioMcp.MlIntelligence.Sdk.Models;

/// <summary>Well-known deployment lifecycle state names.</summary>
public static class AiDeploymentStates
{
    /// <summary>The deployment request was accepted but provisioning has not started.</summary>
    public const string Pending = "pending";

    /// <summary>Resources are being provisioned.</summary>
    public const string Provisioning = "provisioning";

    /// <summary>Provisioning finished and the model is being loaded or started.</summary>
    public const string Starting = "starting";

    /// <summary>The deployment is serving or ready to serve inference requests.</summary>
    public const string Running = "running";

    /// <summary>The deployment is being updated or scaled.</summary>
    public const string Updating = "updating";

    /// <summary>The deployment failed.</summary>
    public const string Failed = "failed";

    /// <summary>The deployment was stopped or deleted.</summary>
    public const string Stopped = "stopped";
}

/// <summary>Describes a deployment target such as a managed ML platform, Kubernetes cluster or local inference server.</summary>
public sealed record AiDeploymentTarget
{
    /// <summary>Gets the target identifier, when registered with a provider.</summary>
    public string? Id { get; init; }

    /// <summary>Gets the target kind, such as <c>local</c>, <c>kubernetes</c>, <c>aws-sagemaker</c> or <c>azure-ml</c>.</summary>
    public required string Kind { get; init; }

    /// <summary>Gets the human-readable target name, when known.</summary>
    public string? Name { get; init; }

    /// <summary>Gets the identifier of the provider that owns the target, when applicable.</summary>
    public string? ProviderId { get; init; }

    /// <summary>Gets the region or zone, when applicable.</summary>
    public string? Region { get; init; }

    /// <summary>Gets the endpoint associated with the target, when known.</summary>
    public string? Endpoint { get; init; }

    /// <summary>Gets provider-specific target configuration.</summary>
    public IReadOnlyDictionary<string, JsonElement> Configuration { get; init; } = new Dictionary<string, JsonElement>();
}

/// <summary>Describes the inference environment a deployment needs.</summary>
public sealed record AiInferenceEnvironment
{
    /// <summary>Gets the inference runtime or server, such as <c>onnxruntime</c> or a custom server.</summary>
    public string? Runtime { get; init; }

    /// <summary>Gets the required accelerator backend, such as <c>cpu</c>, <c>cuda</c> or <c>metal</c>.</summary>
    public string? AcceleratorBackend { get; init; }

    /// <summary>Gets a container image that provides the runtime, when applicable.</summary>
    public string? ContainerImage { get; init; }

    /// <summary>Gets runtime dependencies or packages, when known.</summary>
    public IReadOnlyList<string> Dependencies { get; init; } = [];

    /// <summary>Gets non-secret environment variables required at runtime.</summary>
    public IReadOnlyDictionary<string, string> EnvironmentVariables { get; init; } = new Dictionary<string, string>();

    /// <summary>Gets compute requirements for the inference environment, when known.</summary>
    public AiResourceRequirements? Requirements { get; init; }
}

/// <summary>A model packaged for deployment: one or more artifacts plus packaging metadata.</summary>
public sealed record AiModelPackage
{
    /// <summary>Gets identifiers or paths of the artifacts that make up the package.</summary>
    public IReadOnlyList<string> ArtifactIds { get; init; } = [];

    /// <summary>Gets the package format or convention, such as a directory bundle or exported model file format.</summary>
    public string? Format { get; init; }

    /// <summary>Gets an entry point or entry module, when applicable.</summary>
    public string? EntryPoint { get; init; }

    /// <summary>Gets compute requirements for serving the package, when known.</summary>
    public AiResourceRequirements? Requirements { get; init; }

    /// <summary>Gets packaging metadata.</summary>
    public IReadOnlyDictionary<string, JsonElement> Metadata { get; init; } = new Dictionary<string, JsonElement>();
}

/// <summary>Full deployment configuration passed to a deployment provider.</summary>
public sealed record AiDeploymentConfiguration
{
    /// <summary>Gets the project identifier.</summary>
    public required string ProjectId { get; init; }

    /// <summary>Gets the experiment identifier being deployed, when applicable.</summary>
    public string? ExperimentId { get; init; }

    /// <summary>Gets the selected target.</summary>
    public required AiDeploymentTarget Target { get; init; }

    /// <summary>Gets the packaged model.</summary>
    public required AiModelPackage Package { get; init; }

    /// <summary>Gets the inference environment.</summary>
    public required AiInferenceEnvironment Environment { get; init; }

    /// <summary>Gets compute requirements for the deployment.</summary>
    public AiResourceRequirements? Requirements { get; init; }

    /// <summary>Gets provider-specific deployment settings such as replicas or autoscaling policy.</summary>
    public IReadOnlyDictionary<string, JsonElement> Settings { get; init; } = new Dictionary<string, JsonElement>();
}

/// <summary>Input passed to a deployment provider's assessment method.</summary>
public sealed record AiDeploymentAssessmentRequest
{
    /// <summary>Gets the project identifier, when a project is in scope.</summary>
    public string? ProjectId { get; init; }

    /// <summary>Gets the experiment identifier, when applicable.</summary>
    public string? ExperimentId { get; init; }

    /// <summary>Gets artifact identifiers that would be deployed.</summary>
    public IReadOnlyList<string> ArtifactIds { get; init; } = [];

    /// <summary>Gets compute requirements for the deployment, when known.</summary>
    public AiResourceRequirements? Requirements { get; init; }

    /// <summary>Gets the requested target kind, when the caller has one in mind.</summary>
    public string? TargetKind { get; init; }

    /// <summary>Gets caller preferences such as budget, latency or region hints.</summary>
    public IReadOnlyDictionary<string, JsonElement> Preferences { get; init; } = new Dictionary<string, JsonElement>();
}

/// <summary>Provider guidance for whether and how a workload fits a deployment target.</summary>
public sealed record AiDeploymentGuidance
{
    /// <summary>Gets the provider identifier that produced the guidance.</summary>
    public string ProviderId { get; init; } = "";

    /// <summary>Gets the target kind the guidance applies to, when specific.</summary>
    public string? TargetKind { get; init; }

    /// <summary>Gets a concise summary of the recommendation.</summary>
    public required string Summary { get; init; }

    /// <summary>Gets a value indicating whether the provider recommends this target for the workload.</summary>
    public bool Recommended { get; init; }

    /// <summary>Gets practical considerations and trade-offs such as cost, latency or operational effort.</summary>
    public IReadOnlyList<string> Considerations { get; init; } = [];

    /// <summary>Gets warnings or blockers.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];
}

/// <summary>Input passed to a deployment provider to create a deployment.</summary>
public sealed record AiDeploymentRequest
{
    /// <summary>Gets the deployment configuration.</summary>
    public required AiDeploymentConfiguration Configuration { get; init; }
}

/// <summary>A deployment managed by a deployment provider.</summary>
public sealed record AiDeployment
{
    /// <summary>Gets the deployment identifier assigned by the provider or container.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the owning project identifier.</summary>
    public required string ProjectId { get; init; }

    /// <summary>Gets the experiment identifier being deployed, when applicable.</summary>
    public string? ExperimentId { get; init; }

    /// <summary>Gets the identifier of the provider managing the deployment.</summary>
    public string ProviderId { get; init; } = "";

    /// <summary>Gets the deployment target, when known.</summary>
    public AiDeploymentTarget? Target { get; init; }

    /// <summary>Gets the deployment state; see <see cref="AiDeploymentStates"/>.</summary>
    public string State { get; init; } = AiDeploymentStates.Pending;

    /// <summary>Gets the inference endpoint, when available.</summary>
    public string? Endpoint { get; init; }

    /// <summary>Gets a human-readable status message, when available.</summary>
    public string? Message { get; init; }

    /// <summary>Gets the UTC timestamp when the deployment was created.</summary>
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;

    /// <summary>Gets the UTC timestamp when the deployment was last updated.</summary>
    public DateTimeOffset UpdatedAt { get; init; } = DateTimeOffset.UtcNow;

    /// <summary>Gets provider-specific metadata.</summary>
    public IReadOnlyDictionary<string, JsonElement> Metadata { get; init; } = new Dictionary<string, JsonElement>();
}

/// <summary>Runtime telemetry for an inference deployment.</summary>
public sealed record AiRuntimeTelemetry
{
    /// <summary>Gets the UTC timestamp of the sample.</summary>
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.UtcNow;

    /// <summary>Gets request throughput in requests per second, when available.</summary>
    public double? RequestsPerSecond { get; init; }

    /// <summary>Gets median request latency in milliseconds, when available.</summary>
    public double? LatencyP50Ms { get; init; }

    /// <summary>Gets 95th percentile request latency in milliseconds, when available.</summary>
    public double? LatencyP95Ms { get; init; }

    /// <summary>Gets the request error rate (0-1), when available.</summary>
    public double? ErrorRate { get; init; }

    /// <summary>Gets CPU utilisation percentage (0-100), when available.</summary>
    public double? CpuUtilizationPercent { get; init; }

    /// <summary>Gets memory in use in bytes, when available.</summary>
    public long? MemoryBytes { get; init; }

    /// <summary>Gets accelerator utilisation percentage (0-100), when available.</summary>
    public double? GpuUtilizationPercent { get; init; }

    /// <summary>Gets the pending request queue depth, when available.</summary>
    public double? QueueDepth { get; init; }

    /// <summary>Gets additional runtime metrics.</summary>
    public IReadOnlyDictionary<string, double> Metrics { get; init; } = new Dictionary<string, double>();
}

/// <summary>The observed status of a deployment.</summary>
public sealed record AiDeploymentStatus
{
    /// <summary>Gets the deployment identifier.</summary>
    public required string DeploymentId { get; init; }

    /// <summary>Gets the observed deployment state; see <see cref="AiDeploymentStates"/>.</summary>
    public required string State { get; init; }

    /// <summary>Gets a human-readable status message, when available.</summary>
    public string? Message { get; init; }

    /// <summary>Gets the inference endpoint, when available.</summary>
    public string? Endpoint { get; init; }

    /// <summary>Gets the number of running replicas, when applicable.</summary>
    public int? Replicas { get; init; }

    /// <summary>Gets the UTC timestamp when the status was observed.</summary>
    public DateTimeOffset ObservedAt { get; init; } = DateTimeOffset.UtcNow;

    /// <summary>Gets the latest runtime telemetry sample, when available.</summary>
    public AiRuntimeTelemetry? Telemetry { get; init; }
}
