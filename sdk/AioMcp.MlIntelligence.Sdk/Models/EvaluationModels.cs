namespace AioMcp.MlIntelligence.Sdk.Models;

/// <summary>Input passed to an evaluation provider.</summary>
public sealed record AiEvaluationRequest
{
    /// <summary>Gets the project identifier.</summary>
    public required string ProjectId { get; init; }

    /// <summary>Gets the absolute path of the AI project root.</summary>
    public required string ProjectRootPath { get; init; }

    /// <summary>Gets the experiment identifier being evaluated.</summary>
    public required string ExperimentId { get; init; }

    /// <summary>Gets the model definition, when available.</summary>
    public AiModelDefinition? Model { get; init; }

    /// <summary>Gets artifacts associated with the experiment that the provider may inspect.</summary>
    public IReadOnlyList<AiModelArtifact> Artifacts { get; init; } = [];

    /// <summary>Gets dataset references available for evaluation, typically validation and test sets.</summary>
    public IReadOnlyList<AiDatasetReference> Datasets { get; init; } = [];

    /// <summary>Gets requested metric names. Empty means the provider's defaults.</summary>
    public IReadOnlyList<string> Metrics { get; init; } = [];

    /// <summary>Gets evaluation parameters such as thresholds, subsets or decoding settings.</summary>
    public IReadOnlyDictionary<string, JsonElement> Parameters { get; init; } = new Dictionary<string, JsonElement>();

    /// <summary>Gets an optional training job identifier to associate with the evaluation.</summary>
    public string? TrainingJobId { get; init; }
}

/// <summary>The result of evaluating a model artifact or experiment.</summary>
public sealed record AiEvaluationResult
{
    /// <summary>Gets the evaluation identifier, assigned by the container.</summary>
    public string Id { get; init; } = "";

    /// <summary>Gets the evaluated experiment identifier.</summary>
    public string ExperimentId { get; init; } = "";

    /// <summary>Gets the identifier of the provider that produced the result.</summary>
    public string ProviderId { get; init; } = "";

    /// <summary>Gets a value indicating whether the evaluation completed successfully.</summary>
    public bool Success { get; init; } = true;

    /// <summary>Gets primary evaluation metrics by name, such as accuracy or F1.</summary>
    public IReadOnlyDictionary<string, double> Metrics { get; init; } = new Dictionary<string, double>();

    /// <summary>Gets a concise human-readable interpretation of the result.</summary>
    public string? Summary { get; init; }

    /// <summary>Gets optional detailed breakdown, such as per-class or per-slice metrics.</summary>
    public JsonNode? Breakdown { get; init; }

    /// <summary>Gets artifacts produced by the evaluation, such as a report file.</summary>
    public IReadOnlyList<AiModelArtifactRegistration> Artifacts { get; init; } = [];

    /// <summary>Gets non-fatal warnings, for example small sample sizes.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <summary>Gets structured failure details when <see cref="Success"/> is <see langword="false"/>.</summary>
    public AiFailure? Failure { get; init; }

    /// <summary>Gets the UTC timestamp when the evaluation started.</summary>
    public DateTimeOffset StartedAt { get; init; } = DateTimeOffset.UtcNow;

    /// <summary>Gets the UTC timestamp when the evaluation completed.</summary>
    public DateTimeOffset? CompletedAt { get; init; }

    /// <summary>Gets the elapsed evaluation duration in milliseconds.</summary>
    public long? DurationMs { get; init; }
}

/// <summary>Input passed to a benchmark provider.</summary>
public sealed record AiBenchmarkRequest
{
    /// <summary>Gets the project identifier.</summary>
    public required string ProjectId { get; init; }

    /// <summary>Gets the absolute path of the AI project root.</summary>
    public required string ProjectRootPath { get; init; }

    /// <summary>Gets the experiment identifier being benchmarked.</summary>
    public required string ExperimentId { get; init; }

    /// <summary>Gets the model definition, when available.</summary>
    public AiModelDefinition? Model { get; init; }

    /// <summary>Gets artifacts associated with the experiment that the provider may inspect.</summary>
    public IReadOnlyList<AiModelArtifact> Artifacts { get; init; } = [];

    /// <summary>Gets dataset references available for benchmarking.</summary>
    public IReadOnlyList<AiDatasetReference> Datasets { get; init; } = [];

    /// <summary>Gets benchmark names or suites to run. Empty means the provider's defaults.</summary>
    public IReadOnlyList<string> Benchmarks { get; init; } = [];

    /// <summary>Gets benchmark parameters such as shot count, sample limits or decoding settings.</summary>
    public IReadOnlyDictionary<string, JsonElement> Parameters { get; init; } = new Dictionary<string, JsonElement>();

    /// <summary>Gets an optional training job identifier to associate with the benchmark.</summary>
    public string? TrainingJobId { get; init; }
}

/// <summary>The result of benchmarking a model artifact or experiment.</summary>
public sealed record AiBenchmarkResult
{
    /// <summary>Gets the benchmark run identifier, assigned by the container.</summary>
    public string Id { get; init; } = "";

    /// <summary>Gets the benchmarked experiment identifier.</summary>
    public string ExperimentId { get; init; } = "";

    /// <summary>Gets the identifier of the provider that produced the result.</summary>
    public string ProviderId { get; init; } = "";

    /// <summary>Gets a value indicating whether the benchmark completed successfully.</summary>
    public bool Success { get; init; } = true;

    /// <summary>Gets primary benchmark scores by name, such as pass@1 or latency p50.</summary>
    public IReadOnlyDictionary<string, double> Scores { get; init; } = new Dictionary<string, double>();

    /// <summary>Gets a concise human-readable interpretation of the benchmark result.</summary>
    public string? Summary { get; init; }

    /// <summary>Gets optional detailed breakdown, such as per-task scores.</summary>
    public JsonNode? Breakdown { get; init; }

    /// <summary>Gets artifacts produced by the benchmark, such as a report file.</summary>
    public IReadOnlyList<AiModelArtifactRegistration> Artifacts { get; init; } = [];

    /// <summary>Gets non-fatal warnings, for example a limited sample of tasks.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <summary>Gets structured failure details when <see cref="Success"/> is <see langword="false"/>.</summary>
    public AiFailure? Failure { get; init; }

    /// <summary>Gets the UTC timestamp when the benchmark started.</summary>
    public DateTimeOffset StartedAt { get; init; } = DateTimeOffset.UtcNow;

    /// <summary>Gets the UTC timestamp when the benchmark completed.</summary>
    public DateTimeOffset? CompletedAt { get; init; }

    /// <summary>Gets the elapsed benchmark duration in milliseconds.</summary>
    public long? DurationMs { get; init; }
}
