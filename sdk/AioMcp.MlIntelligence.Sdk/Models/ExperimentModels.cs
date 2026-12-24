namespace AioMcp.MlIntelligence.Sdk.Models;

/// <summary>A persisted experiment definition and its history.</summary>
/// <remarks>
/// The record captures what was configured, which datasets and model architecture were used,
/// seeds, hardware, training jobs, evaluation and benchmark results, artifacts, and any failure.
/// </remarks>
public sealed record AiExperimentRecord
{
    /// <summary>Gets the experiment identifier (prefixed <c>exp_</c>).</summary>
    public required string Id { get; init; }

    /// <summary>Gets the owning project identifier.</summary>
    public required string ProjectId { get; init; }

    /// <summary>Gets the human-readable experiment name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the objective or hypothesis being tested.</summary>
    public string Objective { get; init; } = "";

    /// <summary>Gets the discipline identifier, when specified.</summary>
    public string? DisciplineId { get; init; }

    /// <summary>
    /// Gets the AI framework identifier used by the experiment, when selected. Inherited from the
    /// project at creation time unless overridden.
    /// </summary>
    public string? FrameworkId { get; init; }

    /// <summary>Gets the model definition used by the experiment, when specified.</summary>
    public AiModelDefinition? Model { get; init; }

    /// <summary>Gets frozen dataset references captured for reproducibility.</summary>
    public IReadOnlyList<AiDatasetReference> Datasets { get; init; } = [];

    /// <summary>Gets experiment hyperparameters.</summary>
    public IReadOnlyDictionary<string, JsonElement> Hyperparameters { get; init; } = new Dictionary<string, JsonElement>();

    /// <summary>Gets additional experiment configuration.</summary>
    public IReadOnlyDictionary<string, JsonElement> Configuration { get; init; } = new Dictionary<string, JsonElement>();

    /// <summary>Gets random seeds used by the experiment, when applicable.</summary>
    public IReadOnlyList<int> Seeds { get; init; } = [];

    /// <summary>Gets experiment tags.</summary>
    public IReadOnlyList<string> Tags { get; init; } = [];

    /// <summary>Gets the experiment status; see <see cref="AiExperimentStatuses"/>.</summary>
    public string Status { get; init; } = AiExperimentStatuses.Created;

    /// <summary>Gets the UTC timestamp when the experiment was created.</summary>
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;

    /// <summary>Gets the UTC timestamp when the experiment record was last updated.</summary>
    public DateTimeOffset UpdatedAt { get; init; } = DateTimeOffset.UtcNow;

    /// <summary>Gets identifiers of training jobs submitted for this experiment, in submission order.</summary>
    public IReadOnlyList<string> TrainingJobIds { get; init; } = [];

    /// <summary>Gets evaluation results recorded for the experiment.</summary>
    public IReadOnlyList<AiEvaluationResult> Evaluations { get; init; } = [];

    /// <summary>Gets benchmark results recorded for the experiment.</summary>
    public IReadOnlyList<AiBenchmarkResult> Benchmarks { get; init; } = [];

    /// <summary>Gets identifiers of artifacts associated with the experiment.</summary>
    public IReadOnlyList<string> ArtifactIds { get; init; } = [];

    /// <summary>Gets structured failure details when the experiment failed, when applicable.</summary>
    public AiFailure? Failure { get; init; }

    /// <summary>Gets the hardware snapshot captured for the experiment, when available.</summary>
    public AiResourceSnapshot? Hardware { get; init; }

    /// <summary>Gets the duration of the latest completed training run in milliseconds, when available.</summary>
    public long? TrainingDurationMs { get; init; }

    /// <summary>Gets warnings accumulated during the experiment.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];
}
