namespace AioMcp.MlIntelligence.Sdk.Models;

/// <summary>Lifecycle status values for an AI project.</summary>
public static class AiProjectStatuses
{
    /// <summary>The project is under active development.</summary>
    public const string Active = "active";

    /// <summary>The project has been archived and is no longer actively developed.</summary>
    public const string Archived = "archived";

    /// <summary>The project has reached its objectives and been completed.</summary>
    public const string Completed = "completed";

    /// <summary>Gets all known project status values.</summary>
    public static IReadOnlyList<string> All { get; } = [Active, Archived, Completed];
}

/// <summary>
/// Well-known identifiers for the default AI project lifecycle stages.
/// </summary>
/// <remarks>
/// Stages are informative checkpoints, not mandatory gates. Not every project uses every stage and
/// specialist plugins may add custom stages through templates or project updates.
/// </remarks>
public static class AiProjectStages
{
    /// <summary>Define the project, its objective and its scope.</summary>
    public const string ProjectCreation = "project-creation";

    /// <summary>Capture configuration, conventions and decisions.</summary>
    public const string Configuration = "configuration";

    /// <summary>Prepare developer tooling, dependencies and runtime environment.</summary>
    public const string EnvironmentPreparation = "environment-preparation";

    /// <summary>Identify, license-check and acquire datasets.</summary>
    public const string DatasetAcquisition = "dataset-acquisition";

    /// <summary>Clean, split, transform and version datasets.</summary>
    public const string DatasetPreparation = "dataset-preparation";

    /// <summary>Choose and document the model architecture and baseline.</summary>
    public const string ArchitectureDefinition = "architecture-definition";

    /// <summary>Implement data pipelines, model code and training code.</summary>
    public const string Implementation = "implementation";

    /// <summary>Run small, reproducible experiments.</summary>
    public const string Experimentation = "experimentation";

    /// <summary>Run training jobs and monitor telemetry.</summary>
    public const string Training = "training";

    /// <summary>Evaluate models against held-out data and baselines.</summary>
    public const string Evaluation = "evaluation";

    /// <summary>Improve efficiency, quality, cost or latency.</summary>
    public const string Optimisation = "optimisation";

    /// <summary>Package models and artifacts for delivery.</summary>
    public const string Export = "export";

    /// <summary>Deploy the model for inference.</summary>
    public const string Deployment = "deployment";

    /// <summary>Returns the ordered default stage definitions.</summary>
    public static IReadOnlyList<AiProjectStageDefinition> GetDefaultDefinitions() =>
    [
        new() { Id = ProjectCreation, Name = "Project creation", Description = "Define objectives, scope and success criteria.", Order = 1 },
        new() { Id = Configuration, Name = "Project configuration", Description = "Capture configuration, conventions and decisions.", Order = 2 },
        new() { Id = EnvironmentPreparation, Name = "Environment preparation", Description = "Prepare runtimes, dependencies and tooling.", Order = 3 },
        new() { Id = DatasetAcquisition, Name = "Dataset acquisition", Description = "Identify, license-check and acquire datasets.", Order = 4 },
        new() { Id = DatasetPreparation, Name = "Dataset preparation", Description = "Clean, split, transform and version datasets.", Order = 5 },
        new() { Id = ArchitectureDefinition, Name = "Architecture definition", Description = "Choose and document the model architecture and baseline.", Order = 6 },
        new() { Id = Implementation, Name = "Implementation", Description = "Implement data, model and training code.", Order = 7 },
        new() { Id = Experimentation, Name = "Experimentation", Description = "Run small, reproducible experiments.", Order = 8 },
        new() { Id = Training, Name = "Training", Description = "Run training jobs and monitor telemetry.", Order = 9 },
        new() { Id = Evaluation, Name = "Evaluation", Description = "Evaluate models against held-out data and baselines.", Order = 10 },
        new() { Id = Optimisation, Name = "Optimisation", Description = "Improve quality, efficiency, cost or latency.", Order = 11 },
        new() { Id = Export, Name = "Export", Description = "Package models and artifacts for delivery.", Order = 12 },
        new() { Id = Deployment, Name = "Deployment", Description = "Deploy the model for inference.", Order = 13 }
    ];
}

/// <summary>Describes one stage of an AI project lifecycle.</summary>
public sealed record AiProjectStageDefinition
{
    /// <summary>Gets the stable machine-readable stage identifier.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the human-readable stage name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets a description of what the stage accomplishes.</summary>
    public string Description { get; init; } = "";

    /// <summary>Gets the stage order within the lifecycle.</summary>
    public int Order { get; init; }

    /// <summary>Gets a value indicating whether the stage may be skipped for some projects.</summary>
    public bool Optional { get; init; } = true;
}

/// <summary>Represents a managed AI project and its lifecycle state.</summary>
public sealed record AiProject
{
    /// <summary>Gets the unique project identifier (prefixed <c>proj_</c>).</summary>
    public required string Id { get; init; }

    /// <summary>Gets the human-readable project name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets a short description of the project.</summary>
    public string Description { get; init; } = "";

    /// <summary>Gets the explicit project objective and success criteria.</summary>
    public string Objective { get; init; } = "";

    /// <summary>Gets the identifier of the primary AI discipline, such as <c>foundations</c> or a specialist discipline.</summary>
    public string DisciplineId { get; init; } = "";

    /// <summary>Gets the identifier of the project template used to scaffold the project.</summary>
    public string? TemplateId { get; init; }

    /// <summary>
    /// Gets the identifier of the AI framework chosen for the project, when one was selected.
    /// <see langword="null"/> means the project is framework-agnostic so far.
    /// </summary>
    public string? FrameworkId { get; init; }

    /// <summary>Gets the lifecycle status; one of <see cref="AiProjectStatuses"/>.</summary>
    public string Status { get; init; } = AiProjectStatuses.Active;

    /// <summary>Gets the current lifecycle stage identifier.</summary>
    public string CurrentStageId { get; init; } = AiProjectStages.ProjectCreation;

    /// <summary>Gets identifiers of stages that have been completed.</summary>
    public IReadOnlyList<string> CompletedStageIds { get; init; } = [];

    /// <summary>Gets additional project-specific lifecycle stages contributed by templates or specialists.</summary>
    public IReadOnlyList<AiProjectStageDefinition> CustomStages { get; init; } = [];

    /// <summary>Gets free-form tags for discovery and grouping.</summary>
    public IReadOnlyList<string> Tags { get; init; } = [];

    /// <summary>Gets discipline- or template-provided project metadata.</summary>
    public IReadOnlyDictionary<string, JsonElement> Metadata { get; init; } = new Dictionary<string, JsonElement>();

    /// <summary>Gets the UTC timestamp when the project was created.</summary>
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;

    /// <summary>Gets the UTC timestamp when the project was last updated.</summary>
    public DateTimeOffset UpdatedAt { get; init; } = DateTimeOffset.UtcNow;
}

/// <summary>
/// Outcome of validating a project definition by a project provider or template.
/// </summary>
public sealed record AiProjectValidationResult
{
    /// <summary>Gets a value indicating whether validation passed.</summary>
    public bool IsValid { get; init; } = true;

    /// <summary>Gets validation errors that must be resolved.</summary>
    public IReadOnlyList<string> Errors { get; init; } = [];

    /// <summary>Gets non-blocking warnings and recommendations.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <summary>Creates a successful validation result.</summary>
    public static AiProjectValidationResult Valid(params string[] warnings) =>
        new() { IsValid = true, Warnings = warnings };

    /// <summary>Creates a failed validation result.</summary>
    public static AiProjectValidationResult Invalid(string error, params string[] warnings) =>
        new() { IsValid = false, Errors = [error], Warnings = warnings };
}

/// <summary>A serializable project summary for listings.</summary>
public sealed record AiProjectSummary
{
    /// <summary>Gets the project identifier.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the project name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the project objective.</summary>
    public string Objective { get; init; } = "";

    /// <summary>Gets the primary discipline identifier.</summary>
    public string DisciplineId { get; init; } = "";

    /// <summary>Gets the selected AI framework identifier, when one was chosen.</summary>
    public string? FrameworkId { get; init; }

    /// <summary>Gets the current lifecycle stage identifier.</summary>
    public string CurrentStageId { get; init; } = "";

    /// <summary>Gets the project status.</summary>
    public string Status { get; init; } = AiProjectStatuses.Active;

    /// <summary>Gets the project path relative to the current AIO project root.</summary>
    public string Path { get; init; } = ".";

    /// <summary>Gets when the project was last updated.</summary>
    public DateTimeOffset UpdatedAt { get; init; }
}
