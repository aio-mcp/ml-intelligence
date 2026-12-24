using AioMcp.MlIntelligence.Sdk.Models;

namespace AioMcp.MlIntelligence.Sdk.Eventing;

/// <summary>
/// Base type for all AI container domain events. Events derive from <see cref="AioEvent"/> and are
/// published through the core AIO-MCP event bus (<see cref="AIO.Sdk.Eventing.IEventBus"/>).
/// </summary>
public abstract record AiEvent : AioEvent
{
    /// <summary>Gets the AI project identifier the event relates to, when applicable.</summary>
    public string? ProjectId { get; init; }

    /// <summary>Gets the experiment identifier the event relates to, when applicable.</summary>
    public string? ExperimentId { get; init; }

    /// <summary>Gets the training job identifier the event relates to, when applicable.</summary>
    public string? TrainingJobId { get; init; }
}

/// <summary>Published when an AI project has been created and scaffolded.</summary>
public sealed record AiProjectCreatedEvent : AiEvent
{
    /// <inheritdoc />
    public override string EventType => AiEventTypes.Project.Created;

    /// <summary>Gets the project name.</summary>
    public string ProjectName { get; init; } = "";

    /// <summary>Gets the project objective.</summary>
    public string Objective { get; init; } = "";

    /// <summary>Gets the discipline identifier.</summary>
    public string DisciplineId { get; init; } = "";

    /// <summary>Gets the template identifier used to scaffold the project.</summary>
    public string? TemplateId { get; init; }

    /// <summary>Gets the selected AI framework identifier, when one was chosen.</summary>
    public string? FrameworkId { get; init; }

    /// <summary>Gets the project path relative to the AIO project root.</summary>
    public string Path { get; init; } = ".";

    /// <summary>Gets the ordered lifecycle stage identifiers defined for the project.</summary>
    public IReadOnlyList<string> StageIds { get; init; } = [];
}

/// <summary>Published when project metadata or lifecycle state is updated.</summary>
public sealed record AiProjectUpdatedEvent : AiEvent
{
    /// <inheritdoc />
    public override string EventType => AiEventTypes.Project.Updated;

    /// <summary>Gets the names of fields that changed.</summary>
    public IReadOnlyList<string> ChangedFields { get; init; } = [];

    /// <summary>Gets the current lifecycle stage identifier after the update.</summary>
    public string? CurrentStageId { get; init; }
}

/// <summary>Published when the current lifecycle stage of a project changes.</summary>
public sealed record AiProjectStageChangedEvent : AiEvent
{
    /// <inheritdoc />
    public override string EventType => AiEventTypes.Project.StageChanged;

    /// <summary>Gets the previous current stage identifier.</summary>
    public string? PreviousStageId { get; init; }

    /// <summary>Gets the new current stage identifier.</summary>
    public string CurrentStageId { get; init; } = "";

    /// <summary>Gets the completed stage identifiers after the transition.</summary>
    public IReadOnlyList<string> CompletedStageIds { get; init; } = [];
}

/// <summary>Published when a project environment has been prepared by the user or a specialist plugin.</summary>
public sealed record AiEnvironmentPreparedEvent : AiEvent
{
    /// <inheritdoc />
    public override string EventType => AiEventTypes.Project.EnvironmentPrepared;

    /// <summary>Gets the environment name or type, such as <c>python-venv</c> or <c>conda</c>.</summary>
    public string Environment { get; init; } = "";

    /// <summary>Gets a summary of what was prepared.</summary>
    public string Summary { get; init; } = "";

    /// <summary>Gets components or dependencies that were prepared.</summary>
    public IReadOnlyList<string> Components { get; init; } = [];
}

/// <summary>Published when a dataset reference is discovered and registered in a project.</summary>
public sealed record AiDatasetDiscoveredEvent : AiEvent
{
    /// <inheritdoc />
    public override string EventType => AiEventTypes.Dataset.Discovered;

    /// <summary>Gets the project-local dataset identifier.</summary>
    public string DatasetId { get; init; } = "";

    /// <summary>Gets the dataset resource reference.</summary>
    public required AiResourceReference Resource { get; init; }
}

/// <summary>Published when a dataset has been acquired.</summary>
public sealed record AiDatasetAcquiredEvent : AiEvent
{
    /// <inheritdoc />
    public override string EventType => AiEventTypes.Dataset.Acquired;

    /// <summary>Gets the project-local dataset identifier.</summary>
    public string DatasetId { get; init; } = "";

    /// <summary>Gets the dataset resource reference.</summary>
    public required AiResourceReference Resource { get; init; }

    /// <summary>Gets the local path relative to the AI project root, when known.</summary>
    public string? LocalPath { get; init; }
}

/// <summary>Published when dataset preprocessing starts.</summary>
public sealed record AiDatasetPreprocessingStartedEvent : AiEvent
{
    /// <inheritdoc />
    public override string EventType => AiEventTypes.Dataset.PreprocessingStarted;

    /// <summary>Gets the project-local dataset identifier.</summary>
    public string DatasetId { get; init; } = "";

    /// <summary>Gets a description of the preprocessing being started, when known.</summary>
    public string? Description { get; init; }
}

/// <summary>Published when dataset preprocessing completes.</summary>
public sealed record AiDatasetPreprocessingCompletedEvent : AiEvent
{
    /// <inheritdoc />
    public override string EventType => AiEventTypes.Dataset.PreprocessingCompleted;

    /// <summary>Gets the project-local dataset identifier.</summary>
    public string DatasetId { get; init; } = "";

    /// <summary>Gets a summary of the preprocessing outcome, when known.</summary>
    public string? Summary { get; init; }

    /// <summary>Gets structured preprocessing metadata, when known.</summary>
    public IReadOnlyDictionary<string, JsonElement> Metadata { get; init; } = new Dictionary<string, JsonElement>();
}

/// <summary>Published when a model definition is initialised as part of an experiment.</summary>
public sealed record AiModelInitialisedEvent : AiEvent
{
    /// <inheritdoc />
    public override string EventType => AiEventTypes.Modeling.ModelInitialised;

    /// <summary>Gets the model identifier.</summary>
    public string ModelId { get; init; } = "";

    /// <summary>Gets the model name.</summary>
    public string ModelName { get; init; } = "";

    /// <summary>Gets the model type.</summary>
    public string ModelType { get; init; } = "";

    /// <summary>Gets the architecture summary.</summary>
    public string Architecture { get; init; } = "";

    /// <summary>Gets the estimated parameter count, when known.</summary>
    public long? EstimatedParameters { get; init; }
}

/// <summary>Published when an experiment is created.</summary>
public sealed record AiExperimentCreatedEvent : AiEvent
{
    /// <inheritdoc />
    public override string EventType => AiEventTypes.Modeling.ExperimentCreated;

    /// <summary>Gets the experiment name.</summary>
    public string ExperimentName { get; init; } = "";

    /// <summary>Gets the experiment objective.</summary>
    public string Objective { get; init; } = "";

    /// <summary>Gets the model identifier, when a model definition was supplied.</summary>
    public string? ModelId { get; init; }

    /// <summary>Gets the AI framework identifier used by the experiment, when selected.</summary>
    public string? FrameworkId { get; init; }

    /// <summary>Gets registered dataset identifiers referenced by the experiment.</summary>
    public IReadOnlyList<string> DatasetIds { get; init; } = [];

    /// <summary>Gets the experiment hyperparameters.</summary>
    public IReadOnlyDictionary<string, JsonElement> Hyperparameters { get; init; } = new Dictionary<string, JsonElement>();

    /// <summary>Gets the random seeds recorded for the experiment.</summary>
    public IReadOnlyList<int> Seeds { get; init; } = [];
}

/// <summary>Published when a training job starts running.</summary>
public sealed record AiTrainingStartedEvent : AiEvent
{
    /// <inheritdoc />
    public override string EventType => AiEventTypes.Training.Started;

    /// <summary>Gets the executor identifier running the job.</summary>
    public string ExecutorId { get; init; } = "";

    /// <summary>Gets the job definition.</summary>
    public AiTrainingJobDefinition? Definition { get; init; }
}

/// <summary>Published when a training job reports progress.</summary>
public sealed record AiTrainingProgressEvent : AiEvent
{
    /// <inheritdoc />
    public override string EventType => AiEventTypes.Training.Progress;

    /// <summary>Gets the progress snapshot.</summary>
    public required AiJobProgress Progress { get; init; }
}

/// <summary>Published when a training job reports a telemetry sample.</summary>
public sealed record AiTrainingTelemetryEvent : AiEvent
{
    /// <inheritdoc />
    public override string EventType => AiEventTypes.Training.Telemetry;

    /// <summary>Gets the telemetry sample.</summary>
    public required AiTrainingTelemetry Telemetry { get; init; }
}

/// <summary>Published when a training checkpoint is created and registered.</summary>
public sealed record AiCheckpointCreatedEvent : AiEvent
{
    /// <inheritdoc />
    public override string EventType => AiEventTypes.Training.CheckpointCreated;

    /// <summary>Gets the checkpoint information.</summary>
    public required AiCheckpointInfo Checkpoint { get; init; }

    /// <summary>Gets the registered artifact identifier, when registration succeeded.</summary>
    public string? ArtifactId { get; init; }
}

/// <summary>Published when a training job is paused.</summary>
public sealed record AiTrainingPausedEvent : AiEvent
{
    /// <inheritdoc />
    public override string EventType => AiEventTypes.Training.Paused;
}

/// <summary>Published when a training job is resumed.</summary>
public sealed record AiTrainingResumedEvent : AiEvent
{
    /// <inheritdoc />
    public override string EventType => AiEventTypes.Training.Resumed;
}

/// <summary>Published when a training job completes successfully.</summary>
public sealed record AiTrainingCompletedEvent : AiEvent
{
    /// <inheritdoc />
    public override string EventType => AiEventTypes.Training.Completed;

    /// <summary>Gets the training result.</summary>
    public required AiTrainingJobResult Result { get; init; }

    /// <summary>Gets the total run duration in milliseconds.</summary>
    public long? DurationMs { get; init; }
}

/// <summary>Published when a training job fails.</summary>
public sealed record AiTrainingFailedEvent : AiEvent
{
    /// <inheritdoc />
    public override string EventType => AiEventTypes.Training.Failed;

    /// <summary>Gets the structured failure.</summary>
    public required AiFailure Failure { get; init; }

    /// <summary>Gets the elapsed duration in milliseconds before failure, when available.</summary>
    public long? DurationMs { get; init; }
}

/// <summary>Published when an evaluation starts.</summary>
public sealed record AiEvaluationStartedEvent : AiEvent
{
    /// <inheritdoc />
    public override string EventType => AiEventTypes.Evaluation.Started;

    /// <summary>Gets the evaluation identifier.</summary>
    public string EvaluationId { get; init; } = "";

    /// <summary>Gets the provider identifier.</summary>
    public string ProviderId { get; init; } = "";

    /// <summary>Gets requested metric names.</summary>
    public IReadOnlyList<string> Metrics { get; init; } = [];
}

/// <summary>Published when an evaluation completes successfully.</summary>
public sealed record AiEvaluationCompletedEvent : AiEvent
{
    /// <inheritdoc />
    public override string EventType => AiEventTypes.Evaluation.Completed;

    /// <summary>Gets the evaluation identifier.</summary>
    public string EvaluationId { get; init; } = "";

    /// <summary>Gets the provider identifier.</summary>
    public string ProviderId { get; init; } = "";

    /// <summary>Gets the evaluation metrics.</summary>
    public IReadOnlyDictionary<string, double> Metrics { get; init; } = new Dictionary<string, double>();

    /// <summary>Gets the evaluation summary.</summary>
    public string? Summary { get; init; }

    /// <summary>Gets the elapsed duration in milliseconds.</summary>
    public long? DurationMs { get; init; }

    /// <summary>Gets warnings reported by the evaluation.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];
}

/// <summary>Published when an evaluation fails.</summary>
public sealed record AiEvaluationFailedEvent : AiEvent
{
    /// <inheritdoc />
    public override string EventType => AiEventTypes.Evaluation.Failed;

    /// <summary>Gets the evaluation identifier.</summary>
    public string EvaluationId { get; init; } = "";

    /// <summary>Gets the provider identifier.</summary>
    public string ProviderId { get; init; } = "";

    /// <summary>Gets the structured failure.</summary>
    public required AiFailure Failure { get; init; }
}

/// <summary>Published when a benchmark starts.</summary>
public sealed record AiBenchmarkStartedEvent : AiEvent
{
    /// <inheritdoc />
    public override string EventType => AiEventTypes.Evaluation.BenchmarkStarted;

    /// <summary>Gets the benchmark run identifier.</summary>
    public string BenchmarkId { get; init; } = "";

    /// <summary>Gets the provider identifier.</summary>
    public string ProviderId { get; init; } = "";

    /// <summary>Gets requested benchmark names.</summary>
    public IReadOnlyList<string> Benchmarks { get; init; } = [];
}

/// <summary>Published when a benchmark completes successfully.</summary>
public sealed record AiBenchmarkCompletedEvent : AiEvent
{
    /// <inheritdoc />
    public override string EventType => AiEventTypes.Evaluation.BenchmarkCompleted;

    /// <summary>Gets the benchmark run identifier.</summary>
    public string BenchmarkId { get; init; } = "";

    /// <summary>Gets the provider identifier.</summary>
    public string ProviderId { get; init; } = "";

    /// <summary>Gets the benchmark scores.</summary>
    public IReadOnlyDictionary<string, double> Scores { get; init; } = new Dictionary<string, double>();

    /// <summary>Gets the benchmark summary.</summary>
    public string? Summary { get; init; }

    /// <summary>Gets the elapsed duration in milliseconds.</summary>
    public long? DurationMs { get; init; }

    /// <summary>Gets warnings reported by the benchmark.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];
}

/// <summary>Published when a benchmark fails.</summary>
public sealed record AiBenchmarkFailedEvent : AiEvent
{
    /// <inheritdoc />
    public override string EventType => AiEventTypes.Evaluation.BenchmarkFailed;

    /// <summary>Gets the benchmark run identifier.</summary>
    public string BenchmarkId { get; init; } = "";

    /// <summary>Gets the provider identifier.</summary>
    public string ProviderId { get; init; } = "";

    /// <summary>Gets the structured failure.</summary>
    public required AiFailure Failure { get; init; }
}

/// <summary>Published when a model artifact is registered.</summary>
public sealed record AiArtifactRegisteredEvent : AiEvent
{
    /// <inheritdoc />
    public override string EventType => AiEventTypes.Artifacts.Registered;

    /// <summary>Gets the registered artifact.</summary>
    public required AiModelArtifact Artifact { get; init; }
}

/// <summary>Published when a model has been exported.</summary>
public sealed record AiModelExportedEvent : AiEvent
{
    /// <inheritdoc />
    public override string EventType => AiEventTypes.Artifacts.ModelExported;

    /// <summary>Gets the exported artifact identifier.</summary>
    public string ArtifactId { get; init; } = "";

    /// <summary>Gets the export format.</summary>
    public string? Format { get; init; }

    /// <summary>Gets the artifact path relative to the AI project root.</summary>
    public string? Path { get; init; }
}

/// <summary>Published when a deployment is initiated.</summary>
public sealed record AiDeploymentInitiatedEvent : AiEvent
{
    /// <inheritdoc />
    public override string EventType => AiEventTypes.Deployment.Initiated;

    /// <summary>Gets the provider identifier, when a provider was selected.</summary>
    public string? ProviderId { get; init; }

    /// <summary>Gets the deployment identifier, when already assigned.</summary>
    public string? DeploymentId { get; init; }

    /// <summary>Gets the target kind, when known.</summary>
    public string? TargetKind { get; init; }

    /// <summary>Gets a summary of the deployment request.</summary>
    public string? Summary { get; init; }
}

/// <summary>Published when a background job is accepted and queued.</summary>
public sealed record AiBackgroundJobSubmittedEvent : AiEvent
{
    /// <inheritdoc />
    public override string EventType => AiEventTypes.Jobs.Submitted;

    /// <summary>Gets the job type, such as <c>training</c>.</summary>
    public string JobType { get; init; } = "training";

    /// <summary>Gets the executor identifier selected for the job.</summary>
    public string ExecutorId { get; init; } = "";

    /// <summary>Gets the job definition.</summary>
    public required AiTrainingJobDefinition Definition { get; init; }
}

/// <summary>Published when a background job changes state.</summary>
public sealed record AiBackgroundJobStatusChangedEvent : AiEvent
{
    /// <inheritdoc />
    public override string EventType => AiEventTypes.Jobs.StatusChanged;

    /// <summary>Gets the job type, such as <c>training</c>.</summary>
    public string JobType { get; init; } = "training";

    /// <summary>Gets the previous job state.</summary>
    public string PreviousState { get; init; } = "";

    /// <summary>Gets the new job state.</summary>
    public string State { get; init; } = "";

    /// <summary>Gets an optional human-readable message.</summary>
    public string? Message { get; init; }
}

/// <summary>Published when a background job completes successfully.</summary>
public sealed record AiBackgroundJobCompletedEvent : AiEvent
{
    /// <inheritdoc />
    public override string EventType => AiEventTypes.Jobs.Completed;

    /// <summary>Gets the job type, such as <c>training</c>.</summary>
    public string JobType { get; init; } = "training";

    /// <summary>Gets the elapsed duration in milliseconds.</summary>
    public long? DurationMs { get; init; }

    /// <summary>Gets a summary of the outcome.</summary>
    public string? Summary { get; init; }
}

/// <summary>Published when a background job fails.</summary>
public sealed record AiBackgroundJobFailedEvent : AiEvent
{
    /// <inheritdoc />
    public override string EventType => AiEventTypes.Jobs.Failed;

    /// <summary>Gets the job type, such as <c>training</c>.</summary>
    public string JobType { get; init; } = "training";

    /// <summary>Gets the elapsed duration in milliseconds before failure, when available.</summary>
    public long? DurationMs { get; init; }

    /// <summary>Gets the structured failure.</summary>
    public required AiFailure Failure { get; init; }
}

/// <summary>Published when a background job is cancelled.</summary>
public sealed record AiBackgroundJobCancelledEvent : AiEvent
{
    /// <inheritdoc />
    public override string EventType => AiEventTypes.Jobs.Cancelled;

    /// <summary>Gets the job type, such as <c>training</c>.</summary>
    public string JobType { get; init; } = "training";

    /// <summary>Gets the elapsed duration in milliseconds, when available.</summary>
    public long? DurationMs { get; init; }

    /// <summary>Gets an optional cancellation reason.</summary>
    public string? Reason { get; init; }
}

/// <summary>Published when a root container capability execution finishes.</summary>
public sealed record AiCapabilityExecutedEvent : AiEvent
{
    /// <inheritdoc />
    public override string EventType => AiEventTypes.Capability.Executed;

    /// <summary>Gets the executed capability identifier.</summary>
    public string CapabilityId { get; init; } = "";

    /// <summary>Gets a value indicating whether the capability succeeded.</summary>
    public bool Succeeded { get; init; }

    /// <summary>Gets the elapsed duration in milliseconds.</summary>
    public double DurationMs { get; init; }

    /// <summary>Gets the machine-readable error code when the capability failed.</summary>
    public string? ErrorCode { get; init; }

    /// <summary>Gets the error message when the capability failed.</summary>
    public string? Error { get; init; }
}
