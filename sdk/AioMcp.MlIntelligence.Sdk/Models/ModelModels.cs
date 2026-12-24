namespace AioMcp.MlIntelligence.Sdk.Models;

/// <summary>Suggested model categories; specialists may use any string value.</summary>
public static class AiModelTypes
{
    /// <summary>A classical (non-deep) machine-learning model.</summary>
    public const string ClassicalMl = "classical-ml";

    /// <summary>A neural network that is not primarily transformer-based.</summary>
    public const string NeuralNetwork = "neural-network";

    /// <summary>A transformer-based architecture.</summary>
    public const string Transformer = "transformer";

    /// <summary>A deterministic or rule-based model.</summary>
    public const string Deterministic = "deterministic";

    /// <summary>Any other model type.</summary>
    public const string Other = "other";
}

/// <summary>Describes one component of a model architecture so its role can be explained.</summary>
public sealed record AiModelComponent
{
    /// <summary>Gets the component identifier or short name, such as <c>tokenizer</c> or <c>attention</c>.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the human-readable component name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the component kind, such as embedding, attention, encoder or head.</summary>
    public string Kind { get; init; } = "";

    /// <summary>Gets a description of what the component does and how it connects to the rest of the model.</summary>
    public string Description { get; init; } = "";
}

/// <summary>
/// A framework-agnostic description of a model architecture and its configuration.
/// </summary>
/// <remarks>
/// The description is intentionally declarative: implementation details and framework configuration
/// live in <see cref="Configuration"/> and in specialist plugin skills.
/// </remarks>
public sealed record AiModelDefinition
{
    /// <summary>Gets the model identifier unique within the project.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the human-readable model name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the discipline identifier this model belongs to, when known.</summary>
    public string? DisciplineId { get; init; }

    /// <summary>Gets the model type; use a value from <see cref="AiModelTypes"/> or a specialist type.</summary>
    public string Type { get; init; } = AiModelTypes.Other;

    /// <summary>Gets a concise architecture summary, such as "decoder-only transformer, 6 layers, 256 hidden units".</summary>
    public string Architecture { get; init; } = "";

    /// <summary>Gets a description of the model's purpose and behaviour.</summary>
    public string Description { get; init; } = "";

    /// <summary>Gets a description of how data flows from input to output through the components.</summary>
    public string DataFlow { get; init; } = "";

    /// <summary>Gets a description of the expected input representation.</summary>
    public string InputDescription { get; init; } = "";

    /// <summary>Gets a description of the produced output.</summary>
    public string OutputDescription { get; init; } = "";

    /// <summary>Gets an estimate of the parameter count, when known.</summary>
    public long? EstimatedParameters { get; init; }

    /// <summary>Gets the ordered architecture components and what each one does.</summary>
    public IReadOnlyList<AiModelComponent> Components { get; init; } = [];

    /// <summary>Gets discipline-specific configuration such as layer counts or vocabulary size.</summary>
    public IReadOnlyDictionary<string, JsonElement> Configuration { get; init; } = new Dictionary<string, JsonElement>();

    /// <summary>Gets tags describing the model.</summary>
    public IReadOnlyList<string> Tags { get; init; } = [];

    /// <summary>Gets the UTC timestamp when the model definition was first recorded.</summary>
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
}

/// <summary>Well-known lifecycle status values for an experiment record.</summary>
public static class AiExperimentStatuses
{
    /// <summary>The experiment has been defined but not trained or evaluated.</summary>
    public const string Created = "created";

    /// <summary>At least one training job for the experiment is queued or running.</summary>
    public const string Training = "training";

    /// <summary>Training finished and the experiment is ready for evaluation.</summary>
    public const string Completed = "completed";

    /// <summary>The latest training job failed, or the experiment is blocked by a failure.</summary>
    public const string Failed = "failed";

    /// <summary>The experiment has at least one evaluation result.</summary>
    public const string Evaluated = "evaluated";

    /// <summary>The experiment's training was cancelled before completion.</summary>
    public const string Cancelled = "cancelled";
}
