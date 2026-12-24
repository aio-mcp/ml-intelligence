namespace AioMcp.MlIntelligence.Sdk.Models;

/// <summary>Well-known lifecycle state names for background training jobs.</summary>
public static class AiJobStates
{
    /// <summary>The job has been accepted and is waiting to start.</summary>
    public const string Queued = "queued";

    /// <summary>The executor is starting or running the job.</summary>
    public const string Running = "running";

    /// <summary>The job is paused and may be resumed if the executor supports it.</summary>
    public const string Paused = "paused";

    /// <summary>Cancellation has been requested and the job is winding down.</summary>
    public const string Cancelling = "cancelling";

    /// <summary>The job was cancelled.</summary>
    public const string Cancelled = "cancelled";

    /// <summary>The job completed successfully.</summary>
    public const string Succeeded = "succeeded";

    /// <summary>The job failed with a structured failure.</summary>
    public const string Failed = "failed";

    /// <summary>The job was active when the host stopped and is no longer executing.</summary>
    public const string Interrupted = "interrupted";

    /// <summary>Gets the job interruption error code.</summary>
    public const string InterruptedErrorCode = "job_interrupted";

    /// <summary>Gets all job state values.</summary>
    public static IReadOnlyList<string> All { get; } =
        [Queued, Running, Paused, Cancelling, Cancelled, Succeeded, Failed, Interrupted];

    /// <summary>Determines whether a job state is terminal.</summary>
    /// <param name="state">The state name to test.</param>
    /// <returns><see langword="true"/> for cancelled, succeeded, failed or interrupted states.</returns>
    public static bool IsTerminal(string? state) =>
        state is Cancelled or Succeeded or Failed or Interrupted;
}

/// <summary>Compute requirements for a training job or deployment.</summary>
public sealed record AiResourceRequirements
{
    /// <summary>Gets the number of CPU cores required.</summary>
    public int? CpuCores { get; init; }

    /// <summary>Gets the system memory required, in bytes.</summary>
    public long? MemoryBytes { get; init; }

    /// <summary>Gets the number of accelerators (GPUs or equivalent) required.</summary>
    public int? GpuCount { get; init; }

    /// <summary>Gets the accelerator memory required per device, in bytes.</summary>
    public long? GpuMemoryBytes { get; init; }

    /// <summary>Gets the free disk space required, in bytes.</summary>
    public long? DiskBytes { get; init; }

    /// <summary>Gets required accelerator backends, such as <c>cpu</c>, <c>cuda</c>, <c>rocm</c> or <c>metal</c>.</summary>
    public IReadOnlyList<string> AcceleratorBackends { get; init; } = [];

    /// <summary>Gets human-readable notes about the requirements.</summary>
    public string? Notes { get; init; }
}

/// <summary>The immutable definition of a background training job.</summary>
public sealed record AiTrainingJobDefinition
{
    /// <summary>Gets the unique job identifier (prefixed <c>job_</c>).</summary>
    public required string Id { get; init; }

    /// <summary>Gets the owning project identifier.</summary>
    public required string ProjectId { get; init; }

    /// <summary>Gets the experiment identifier the job runs for.</summary>
    public required string ExperimentId { get; init; }

    /// <summary>Gets the identifier of the training executor selected to run the job.</summary>
    public string ExecutorId { get; init; } = "";

    /// <summary>Gets the AI framework identifier the job targets, when the experiment uses one.</summary>
    public string? FrameworkId { get; init; }

    /// <summary>Gets hyperparameter overrides or values for this job.</summary>
    public IReadOnlyDictionary<string, JsonElement> Hyperparameters { get; init; } = new Dictionary<string, JsonElement>();

    /// <summary>Gets executor-specific configuration.</summary>
    public IReadOnlyDictionary<string, JsonElement> Configuration { get; init; } = new Dictionary<string, JsonElement>();

    /// <summary>Gets compute requirements for the job, when known.</summary>
    public AiResourceRequirements? Resources { get; init; }

    /// <summary>Gets random seeds used by the job, when applicable.</summary>
    public IReadOnlyList<int> Seeds { get; init; } = [];

    /// <summary>Gets job tags.</summary>
    public IReadOnlyList<string> Tags { get; init; } = [];

    /// <summary>Gets the job output directory relative to the AI project root.</summary>
    public string OutputDirectory { get; init; } = "";

    /// <summary>Gets the UTC timestamp when the job definition was created.</summary>
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
}

/// <summary>Progress information reported by a training job.</summary>
public sealed record AiJobProgress
{
    /// <summary>Gets overall completion percentage in the range 0 to 100, when known.</summary>
    public double? Percent { get; init; }

    /// <summary>Gets the current step or iteration, when known.</summary>
    public int? CurrentStep { get; init; }

    /// <summary>Gets the planned total steps, when known.</summary>
    public int? TotalSteps { get; init; }

    /// <summary>Gets the current epoch, when known.</summary>
    public int? CurrentEpoch { get; init; }

    /// <summary>Gets the planned total epochs, when known.</summary>
    public int? TotalEpochs { get; init; }

    /// <summary>Gets a short human-readable status message.</summary>
    public string? Message { get; init; }

    /// <summary>Gets the UTC timestamp when the progress was reported.</summary>
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.UtcNow;
}

/// <summary>Resource utilisation observed during a job or deployment.</summary>
public sealed record AiResourceUsage
{
    /// <summary>Gets CPU utilisation percentage (0-100), when available.</summary>
    public double? CpuUtilizationPercent { get; init; }

    /// <summary>Gets accelerator utilisation percentage (0-100), when available.</summary>
    public double? GpuUtilizationPercent { get; init; }

    /// <summary>Gets process or system memory in use, in bytes, when available.</summary>
    public long? MemoryBytes { get; init; }

    /// <summary>Gets accelerator memory in use, in bytes, when available.</summary>
    public long? GpuMemoryBytes { get; init; }

    /// <summary>Gets total accelerator memory available, in bytes, when available.</summary>
    public long? GpuMemoryTotalBytes { get; init; }
}

/// <summary>
/// One training telemetry sample. Every metric is optional so trainers only report what they measure.
/// </summary>
public sealed record AiTrainingTelemetry
{
    /// <summary>Gets the UTC timestamp of the sample.</summary>
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.UtcNow;

    /// <summary>Gets the current epoch, when applicable.</summary>
    public int? Epoch { get; init; }

    /// <summary>Gets the total number of epochs, when applicable.</summary>
    public int? TotalEpochs { get; init; }

    /// <summary>Gets the current step or iteration, when applicable.</summary>
    public int? Step { get; init; }

    /// <summary>Gets the total number of steps, when applicable.</summary>
    public int? TotalSteps { get; init; }

    /// <summary>Gets the training loss, when applicable.</summary>
    public double? TrainingLoss { get; init; }

    /// <summary>Gets the validation loss, when applicable.</summary>
    public double? ValidationLoss { get; init; }

    /// <summary>Gets the current learning rate, when applicable.</summary>
    public double? LearningRate { get; init; }

    /// <summary>Gets the batch size, when applicable.</summary>
    public int? BatchSize { get; init; }

    /// <summary>Gets throughput in samples per second, when available.</summary>
    public double? ThroughputSamplesPerSecond { get; init; }

    /// <summary>Gets the processing duration of the reported step or epoch in milliseconds, when available.</summary>
    public double? DurationMs { get; init; }

    /// <summary>Gets the estimated remaining time in seconds, when available.</summary>
    public double? EstimatedRemainingSeconds { get; init; }

    /// <summary>Gets observed resource utilisation, when available.</summary>
    public AiResourceUsage? Resources { get; init; }

    /// <summary>Gets additional discipline-specific or trainer-specific numeric metrics.</summary>
    public IReadOnlyDictionary<string, double> Metrics { get; init; } = new Dictionary<string, double>();
}

/// <summary>Information about a checkpoint produced during training.</summary>
public sealed record AiCheckpointInfo
{
    /// <summary>Gets the checkpoint name, when provided.</summary>
    public string? Name { get; init; }

    /// <summary>Gets the checkpoint path relative to the AI project root.</summary>
    public required string Path { get; init; }

    /// <summary>Gets the epoch at which the checkpoint was created, when applicable.</summary>
    public int? Epoch { get; init; }

    /// <summary>Gets the step at which the checkpoint was created, when applicable.</summary>
    public int? Step { get; init; }

    /// <summary>Gets the checkpoint format or convention, such as <c>safetensors</c> or a directory bundle.</summary>
    public string? Format { get; init; }

    /// <summary>Gets metrics observed at checkpoint time, such as validation loss.</summary>
    public IReadOnlyDictionary<string, double> Metrics { get; init; } = new Dictionary<string, double>();

    /// <summary>Gets additional checkpoint metadata.</summary>
    public IReadOnlyDictionary<string, JsonElement> Metadata { get; init; } = new Dictionary<string, JsonElement>();
}

/// <summary>A model artifact to register in the project, as reported by a trainer or caller.</summary>
public sealed record AiModelArtifactRegistration
{
    /// <summary>Gets the artifact kind; see <see cref="AiArtifactKinds"/>.</summary>
    public required string Kind { get; init; }

    /// <summary>Gets the artifact path relative to the AI project root.</summary>
    public required string Path { get; init; }

    /// <summary>Gets an optional display name; defaults to the file or directory name.</summary>
    public string? Name { get; init; }

    /// <summary>Gets the artifact format or convention, when applicable.</summary>
    public string? Format { get; init; }

    /// <summary>Gets optional notes about the artifact.</summary>
    public string? Notes { get; init; }

    /// <summary>Gets additional structured metadata.</summary>
    public IReadOnlyDictionary<string, JsonElement> Metadata { get; init; } = new Dictionary<string, JsonElement>();
}

/// <summary>The result returned by a training executor when a job finishes.</summary>
public sealed record AiTrainingJobResult
{
    /// <summary>Gets a value indicating whether training completed successfully.</summary>
    public bool Success { get; init; }

    /// <summary>Gets final metrics such as final training loss or validation accuracy.</summary>
    public IReadOnlyDictionary<string, double> Metrics { get; init; } = new Dictionary<string, double>();

    /// <summary>Gets artifacts produced by the job, to be registered with the project.</summary>
    public IReadOnlyList<AiModelArtifactRegistration> Artifacts { get; init; } = [];

    /// <summary>Gets non-fatal warnings produced by the job.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <summary>Gets a concise summary of the outcome.</summary>
    public string? Summary { get; init; }

    /// <summary>Gets structured failure details when <see cref="Success"/> is <see langword="false"/>.</summary>
    public AiFailure? Failure { get; init; }
}

/// <summary>
/// A persisted snapshot of a background training job, including its definition, live state,
/// latest progress and telemetry, warnings, failure and result.
/// </summary>
public sealed record AiTrainingJobSnapshot
{
    /// <summary>Gets the immutable job definition.</summary>
    public required AiTrainingJobDefinition Definition { get; init; }

    /// <summary>Gets the current job state; see <see cref="AiJobStates"/>.</summary>
    public required string State { get; init; }

    /// <summary>Gets the latest progress report, when available.</summary>
    public AiJobProgress? Progress { get; init; }

    /// <summary>Gets the latest telemetry sample, when available.</summary>
    public AiTrainingTelemetry? LatestTelemetry { get; init; }

    /// <summary>Gets warnings reported by the executor or the job manager.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <summary>Gets structured failure details when the job failed or was interrupted.</summary>
    public AiFailure? Failure { get; init; }

    /// <summary>Gets the training result once the job has finished, when available.</summary>
    public AiTrainingJobResult? Result { get; init; }

    /// <summary>Gets identifiers of artifacts registered for this job, in registration order.</summary>
    public IReadOnlyList<string> ArtifactIds { get; init; } = [];

    /// <summary>Gets a value indicating whether the executor supports pausing the job.</summary>
    public bool SupportsPause { get; init; }

    /// <summary>Gets a value indicating whether the executor supports resuming the job.</summary>
    public bool SupportsResume { get; init; }

    /// <summary>Gets the UTC timestamp when the job was queued.</summary>
    public DateTimeOffset QueuedAt { get; init; } = DateTimeOffset.UtcNow;

    /// <summary>Gets the UTC timestamp when the job started running, when it has started.</summary>
    public DateTimeOffset? StartedAt { get; init; }

    /// <summary>Gets the UTC timestamp when the job reached a terminal state, when finished.</summary>
    public DateTimeOffset? CompletedAt { get; init; }

    /// <summary>Gets the total run duration in milliseconds once finished.</summary>
    public long? DurationMs { get; init; }

    /// <summary>Gets the hardware snapshot captured when the job was submitted, when available.</summary>
    public AiResourceSnapshot? Hardware { get; init; }
}
