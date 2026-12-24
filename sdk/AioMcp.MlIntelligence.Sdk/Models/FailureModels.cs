namespace AioMcp.MlIntelligence.Sdk.Models;

/// <summary>Machine-readable failure category names used by <see cref="AiFailure"/>.</summary>
public static class AiFailureCategories
{
    /// <summary>Input arguments were missing or invalid.</summary>
    public const string Validation = "validation";

    /// <summary>A project, experiment, job or dataset is missing or malformed.</summary>
    public const string Configuration = "configuration";

    /// <summary>The runtime or development environment is not ready.</summary>
    public const string Environment = "environment";

    /// <summary>A dataset is unavailable or unsuitable.</summary>
    public const string Dataset = "dataset";

    /// <summary>Required compute, memory, disk or accelerator resources are unavailable.</summary>
    public const string Resource = "resource";

    /// <summary>Hardware could not satisfy the workload.</summary>
    public const string Hardware = "hardware";

    /// <summary>Training failed or reported an unsuccessful result.</summary>
    public const string Training = "training";

    /// <summary>Evaluation or benchmarking failed.</summary>
    public const string Evaluation = "evaluation";

    /// <summary>Artifact registration, lookup or export failed.</summary>
    public const string Artifact = "artifact";

    /// <summary>An external provider or specialist extension failed.</summary>
    public const string Provider = "provider";

    /// <summary>The operation was cancelled.</summary>
    public const string Cancelled = "cancelled";

    /// <summary>The operation exceeded its time budget.</summary>
    public const string Timeout = "timeout";

    /// <summary>The host stopped while the job was active.</summary>
    public const string HostRestart = "host-restart";

    /// <summary>An unexpected internal error occurred.</summary>
    public const string Internal = "internal";
}

/// <summary>Stable machine-readable error codes returned by container capabilities and failures.</summary>
public static class AiErrorCodes
{
    /// <summary>Input arguments are missing or invalid.</summary>
    public const string InvalidArguments = "invalid_arguments";

    /// <summary>The resolved path escapes the current project root.</summary>
    public const string PathOutsideProject = "path_outside_project";

    /// <summary>The requested AI project was not found.</summary>
    public const string ProjectNotFound = "project_not_found";

    /// <summary>An AI project already exists at the target path.</summary>
    public const string ProjectAlreadyExists = "project_exists";

    /// <summary>The requested project template was not found.</summary>
    public const string TemplateNotFound = "template_not_found";

    /// <summary>The requested AI discipline was not found.</summary>
    public const string DisciplineNotFound = "discipline_not_found";

    /// <summary>The requested AI framework is not registered.</summary>
    public const string FrameworkNotFound = "framework_not_found";

    /// <summary>The requested AI framework is not compatible with the project or experiment discipline.</summary>
    public const string FrameworkNotCompatible = "framework_not_compatible";

    /// <summary>The requested experiment was not found.</summary>
    public const string ExperimentNotFound = "experiment_not_found";

    /// <summary>The requested dataset was not found.</summary>
    public const string DatasetNotFound = "dataset_not_found";

    /// <summary>An equivalent dataset is already registered in the project.</summary>
    public const string DatasetAlreadyRegistered = "dataset_already_registered";

    /// <summary>The requested artifact was not found or its file does not exist.</summary>
    public const string ArtifactNotFound = "artifact_not_found";

    /// <summary>The requested background job was not found.</summary>
    public const string JobNotFound = "job_not_found";

    /// <summary>The job is not in a state that allows the requested operation.</summary>
    public const string JobNotActive = "job_not_active";

    /// <summary>The job is not paused.</summary>
    public const string JobNotPaused = "job_not_paused";

    /// <summary>The executor does not support pausing.</summary>
    public const string PauseNotSupported = "pause_not_supported";

    /// <summary>The executor does not support resuming.</summary>
    public const string ResumeNotSupported = "resume_not_supported";

    /// <summary>The requested training executor was not found.</summary>
    public const string ExecutorNotFound = "executor_not_found";

    /// <summary>No provider or exactly one matching provider could not be resolved.</summary>
    public const string ProviderNotFound = "provider_not_found";

    /// <summary>More than one provider matched and no explicit provider identifier was supplied.</summary>
    public const string ProviderAmbiguous = "provider_ambiguous";

    /// <summary>An external provider reported a failure.</summary>
    public const string ProviderFailed = "provider_failed";

    /// <summary>An external provider did not find the requested resource.</summary>
    public const string ResourceNotFound = "resource_not_found";

    /// <summary>Training job configuration failed validation.</summary>
    public const string ValidationFailed = "validation_failed";

    /// <summary>Evaluation failed.</summary>
    public const string EvaluationFailed = "evaluation_failed";

    /// <summary>Benchmarking failed.</summary>
    public const string BenchmarkFailed = "benchmark_failed";

    /// <summary>Training failed.</summary>
    public const string TrainingFailed = "training_failed";

    /// <summary>The requested operation is not supported.</summary>
    public const string UnsupportedOperation = "unsupported_operation";

    /// <summary>A capability or tool could not complete the operation.</summary>
    public const string ExecutionFailed = "execution_failed";

    /// <summary>The AI container runtime has not been initialised.</summary>
    public const string RuntimeNotInitialised = "runtime_not_initialised";

    /// <summary>An unexpected internal error occurred.</summary>
    public const string InternalError = "internal_error";
}

/// <summary>A structured diagnostic attached to a failure or warning.</summary>
public sealed record AiDiagnostic
{
    /// <summary>Gets the diagnostic name or key.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the human-readable diagnostic message.</summary>
    public string? Message { get; init; }

    /// <summary>Gets optional structured diagnostic data.</summary>
    public JsonElement? Data { get; init; }
}

/// <summary>
/// Structured, actionable failure information for AI development operations and background jobs.
/// </summary>
public sealed record AiFailure
{
    /// <summary>Gets the lifecycle stage or operation where the failure occurred, such as <c>training</c>.</summary>
    public required string Stage { get; init; }

    /// <summary>Gets the failure category; see <see cref="AiFailureCategories"/>.</summary>
    public required string Category { get; init; }

    /// <summary>Gets a human-readable explanation of what failed.</summary>
    public required string Message { get; init; }

    /// <summary>Gets the machine-readable error code, when available.</summary>
    public string? ErrorCode { get; init; }

    /// <summary>Gets the related project identifier, when known.</summary>
    public string? ProjectId { get; init; }

    /// <summary>Gets the related experiment identifier, when known.</summary>
    public string? ExperimentId { get; init; }

    /// <summary>Gets the related training job identifier, when known.</summary>
    public string? TrainingJobId { get; init; }

    /// <summary>Gets supporting diagnostics collected when the failure occurred.</summary>
    public IReadOnlyList<AiDiagnostic> Diagnostics { get; init; } = [];

    /// <summary>Gets concrete investigation or recovery steps for the user or agent.</summary>
    public IReadOnlyList<string> SuggestedActions { get; init; } = [];

    /// <summary>Gets a value indicating whether retrying the operation may succeed.</summary>
    public bool Retryable { get; init; }

    /// <summary>Gets the UTC timestamp when the failure was recorded.</summary>
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.UtcNow;
}
