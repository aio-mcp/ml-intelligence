namespace AioMcp.MlIntelligence.Sdk.Eventing;

/// <summary>
/// Stable event type names for every event published by the AI container.
/// </summary>
/// <remarks>
/// Event types are part of the public contract. Add new members and properties rather than renaming
/// existing ones; bump the event's <see cref="AIO.Sdk.Eventing.IAioEvent.Version"/> when the meaning
/// of an existing payload changes.
/// </remarks>
public static class AiEventTypes
{
    /// <summary>Project lifecycle events.</summary>
    public static class Project
    {
        /// <summary>Published when an AI project is created and scaffolded.</summary>
        public const string Created = "ai.project.created";

        /// <summary>Published when project metadata or lifecycle state is updated.</summary>
        public const string Updated = "ai.project.updated";

        /// <summary>Published when the current lifecycle stage changes.</summary>
        public const string StageChanged = "ai.project.stage.changed";

        /// <summary>Published when the project environment has been prepared.</summary>
        public const string EnvironmentPrepared = "ai.environment.prepared";
    }

    /// <summary>Dataset lifecycle events.</summary>
    public static class Dataset
    {
        /// <summary>Published when a dataset reference is discovered and registered in a project.</summary>
        public const string Discovered = "ai.dataset.discovered";

        /// <summary>Published when a dataset has been acquired.</summary>
        public const string Acquired = "ai.dataset.acquired";

        /// <summary>Published when dataset preprocessing starts.</summary>
        public const string PreprocessingStarted = "ai.dataset.preprocessing.started";

        /// <summary>Published when dataset preprocessing completes.</summary>
        public const string PreprocessingCompleted = "ai.dataset.preprocessing.completed";
    }

    /// <summary>Model and experiment events.</summary>
    public static class Modeling
    {
        /// <summary>Published when a model definition is initialised as part of an experiment.</summary>
        public const string ModelInitialised = "ai.model.initialised";

        /// <summary>Published when an experiment is created.</summary>
        public const string ExperimentCreated = "ai.experiment.created";
    }

    /// <summary>Training lifecycle events.</summary>
    public static class Training
    {
        /// <summary>Published when a training job starts running.</summary>
        public const string Started = "ai.training.started";

        /// <summary>Published when a training job reports progress.</summary>
        public const string Progress = "ai.training.progress";

        /// <summary>Published when a training job reports a telemetry sample.</summary>
        public const string Telemetry = "ai.training.telemetry";

        /// <summary>Published when a training checkpoint is created.</summary>
        public const string CheckpointCreated = "ai.checkpoint.created";

        /// <summary>Published when a training job is paused.</summary>
        public const string Paused = "ai.training.paused";

        /// <summary>Published when a training job is resumed.</summary>
        public const string Resumed = "ai.training.resumed";

        /// <summary>Published when a training job completes successfully.</summary>
        public const string Completed = "ai.training.completed";

        /// <summary>Published when a training job fails.</summary>
        public const string Failed = "ai.training.failed";
    }

    /// <summary>Evaluation and benchmark events.</summary>
    public static class Evaluation
    {
        /// <summary>Published when an evaluation starts.</summary>
        public const string Started = "ai.evaluation.started";

        /// <summary>Published when an evaluation completes successfully.</summary>
        public const string Completed = "ai.evaluation.completed";

        /// <summary>Published when an evaluation fails.</summary>
        public const string Failed = "ai.evaluation.failed";

        /// <summary>Published when a benchmark starts.</summary>
        public const string BenchmarkStarted = "ai.benchmark.started";

        /// <summary>Published when a benchmark completes successfully.</summary>
        public const string BenchmarkCompleted = "ai.benchmark.completed";

        /// <summary>Published when a benchmark fails.</summary>
        public const string BenchmarkFailed = "ai.benchmark.failed";
    }

    /// <summary>Artifact lifecycle events.</summary>
    public static class Artifacts
    {
        /// <summary>Published when a model artifact is registered.</summary>
        public const string Registered = "ai.artifact.registered";

        /// <summary>Published when a model is exported for delivery.</summary>
        public const string ModelExported = "ai.model.exported";
    }

    /// <summary>Deployment events.</summary>
    public static class Deployment
    {
        /// <summary>Published when a deployment is initiated through a deployment provider.</summary>
        public const string Initiated = "ai.deployment.initiated";
    }

    /// <summary>Background job lifecycle events.</summary>
    public static class Jobs
    {
        /// <summary>Published when a background job is accepted and queued.</summary>
        public const string Submitted = "ai.job.submitted";

        /// <summary>Published when a background job changes state.</summary>
        public const string StatusChanged = "ai.job.status.changed";

        /// <summary>Published when a background job completes successfully.</summary>
        public const string Completed = "ai.job.completed";

        /// <summary>Published when a background job fails.</summary>
        public const string Failed = "ai.job.failed";

        /// <summary>Published when a background job is cancelled.</summary>
        public const string Cancelled = "ai.job.cancelled";
    }

    /// <summary>Capability execution events.</summary>
    public static class Capability
    {
        /// <summary>Published when a root container capability execution finishes, succeeds or fails.</summary>
        public const string Executed = "ai.capability.executed";
    }
}
