namespace AioMcp.MlIntelligence.Sdk.Models;

/// <summary>Common model artifact kinds. Specialists may define additional kinds.</summary>
public static class AiArtifactKinds
{
    /// <summary>An intermediate training checkpoint.</summary>
    public const string Checkpoint = "checkpoint";

    /// <summary>A saved model weights file.</summary>
    public const string ModelWeights = "model-weights";

    /// <summary>The final trained model artifact or bundle.</summary>
    public const string FinalModel = "final-model";

    /// <summary>A tokenizer or vocabulary artifact.</summary>
    public const string Tokenizer = "tokenizer";

    /// <summary>A model architecture or runtime configuration file.</summary>
    public const string ModelConfiguration = "model-configuration";

    /// <summary>An evaluation report.</summary>
    public const string EvaluationReport = "evaluation-report";

    /// <summary>A packaged model prepared for inference or deployment.</summary>
    public const string ExportedModel = "exported-model";

    /// <summary>Training logs or metrics export.</summary>
    public const string TrainingLog = "training-log";

    /// <summary>An intermediate artifact that is not a model weights file.</summary>
    public const string Intermediate = "intermediate";

    /// <summary>Any other artifact kind.</summary>
    public const string Other = "other";
}

/// <summary>
/// A registered model artifact associated with its originating project, experiment and job.
/// </summary>
public sealed record AiModelArtifact
{
    /// <summary>Gets the artifact identifier (prefixed <c>art_</c>).</summary>
    public required string Id { get; init; }

    /// <summary>Gets the owning project identifier.</summary>
    public required string ProjectId { get; init; }

    /// <summary>Gets the originating experiment identifier, when applicable.</summary>
    public string? ExperimentId { get; init; }

    /// <summary>Gets the originating training job identifier, when applicable.</summary>
    public string? TrainingJobId { get; init; }

    /// <summary>Gets the artifact kind; see <see cref="AiArtifactKinds"/>.</summary>
    public required string Kind { get; init; }

    /// <summary>Gets the display name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the artifact path relative to the AI project root.</summary>
    public required string Path { get; init; }

    /// <summary>Gets the format or convention of the artifact, when known.</summary>
    public string? Format { get; init; }

    /// <summary>Gets the artifact size in bytes, when known.</summary>
    public long? SizeBytes { get; init; }

    /// <summary>Gets a value indicating whether the artifact path is a directory bundle.</summary>
    public bool IsDirectory { get; init; }

    /// <summary>Gets the identifier of the provider that registered the artifact.</summary>
    public required string ProviderId { get; init; }

    /// <summary>Gets optional notes about the artifact.</summary>
    public string? Notes { get; init; }

    /// <summary>Gets additional structured metadata.</summary>
    public IReadOnlyDictionary<string, JsonElement> Metadata { get; init; } = new Dictionary<string, JsonElement>();

    /// <summary>Gets the UTC timestamp when the artifact was registered.</summary>
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
}

/// <summary>Context supplied when asking a model artifact provider to register an artifact.</summary>
public sealed record AiArtifactRegistrationRequest
{
    /// <summary>Gets the owning project identifier.</summary>
    public required string ProjectId { get; init; }

    /// <summary>Gets the absolute path of the AI project root.</summary>
    public required string ProjectRootPath { get; init; }

    /// <summary>Gets the originating experiment identifier, when applicable.</summary>
    public string? ExperimentId { get; init; }

    /// <summary>Gets the originating training job identifier, when applicable.</summary>
    public string? TrainingJobId { get; init; }

    /// <summary>Gets the caller's artifact registration.</summary>
    public required AiModelArtifactRegistration Registration { get; init; }
}
