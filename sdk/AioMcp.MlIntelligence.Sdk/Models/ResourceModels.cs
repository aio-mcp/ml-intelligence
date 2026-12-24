namespace AioMcp.MlIntelligence.Sdk.Models;

/// <summary>Well-known external resource type identifiers.</summary>
public static class AiResourceTypes
{
    /// <summary>A dataset or data collection.</summary>
    public const string Dataset = "dataset";

    /// <summary>A model, checkpoint or model family.</summary>
    public const string Model = "model";

    /// <summary>A research paper or technical report.</summary>
    public const string Paper = "paper";

    /// <summary>An interactive demo or space.</summary>
    public const string Space = "space";

    /// <summary>A benchmark or evaluation suite.</summary>
    public const string Benchmark = "benchmark";

    /// <summary>Any other external resource type.</summary>
    public const string Other = "other";
}

/// <summary>Describes access or licensing requirements for an external resource.</summary>
public sealed record AiAccessRequirement
{
    /// <summary>Gets a value indicating whether authentication is required to access the resource.</summary>
    public bool RequiresAuthentication { get; init; }

    /// <summary>Gets a value indicating whether the user must accept a license or usage agreement.</summary>
    public bool RequiresLicenseAcceptance { get; init; }

    /// <summary>Gets the license name, when known.</summary>
    public string? License { get; init; }

    /// <summary>Gets the license URI, when known.</summary>
    public string? LicenseUrl { get; init; }

    /// <summary>Gets additional access notes for the user.</summary>
    public string? Notes { get; init; }
}

/// <summary>
/// A provider-neutral reference to an external AI resource such as a dataset, model or paper.
/// </summary>
/// <remarks>
/// The root container references external resources but does not download or manage them.
/// Specialist plugins and integrations own acquisition, caching and format handling.
/// </remarks>
public sealed record AiResourceReference
{
    /// <summary>Gets the identifier of the provider that owns the resource.</summary>
    public required string Provider { get; init; }

    /// <summary>Gets the resource type; use a value from <see cref="AiResourceTypes"/> or a specialist type.</summary>
    public required string ResourceType { get; init; }

    /// <summary>Gets the provider's identifier for the resource.</summary>
    public required string ExternalId { get; init; }

    /// <summary>Gets the version, revision, commit or tag of the resource, when applicable.</summary>
    public string? Version { get; init; }

    /// <summary>Gets the human-readable title, when known.</summary>
    public string? Title { get; init; }

    /// <summary>Gets a short description, when known.</summary>
    public string? Description { get; init; }

    /// <summary>Gets the canonical location, such as a URL or repository path, when known.</summary>
    public string? Location { get; init; }

    /// <summary>Gets access and licensing requirements, when known.</summary>
    public AiAccessRequirement? Access { get; init; }

    /// <summary>Gets provider-specific structured metadata.</summary>
    public IReadOnlyDictionary<string, JsonElement> Metadata { get; init; } = new Dictionary<string, JsonElement>();
}

/// <summary>Well-known lifecycle status values for a dataset registered in a project.</summary>
public static class AiDatasetStatuses
{
    /// <summary>The dataset has been referenced but not acquired.</summary>
    public const string Referenced = "referenced";

    /// <summary>The dataset has been acquired and is available locally or at its resolved location.</summary>
    public const string Acquired = "acquired";

    /// <summary>Dataset preprocessing or preparation is in progress.</summary>
    public const string Preparing = "preparing";

    /// <summary>Dataset preprocessing or preparation completed.</summary>
    public const string Prepared = "prepared";

    /// <summary>Acquisition or preparation failed.</summary>
    public const string Failed = "failed";

    /// <summary>Gets all dataset status values.</summary>
    public static IReadOnlyList<string> All { get; } = [Referenced, Acquired, Preparing, Prepared, Failed];
}

/// <summary>Common dataset roles in an AI project.</summary>
public static class AiDatasetRoles
{
    /// <summary>Data used to fit model parameters.</summary>
    public const string Training = "training";

    /// <summary>Data used to tune hyperparameters and detect overfitting.</summary>
    public const string Validation = "validation";

    /// <summary>Held-out data used for final unbiased evaluation.</summary>
    public const string Test = "test";

    /// <summary>Unlabelled data used for self-supervised or representation learning.</summary>
    public const string Unlabelled = "unlabelled";

    /// <summary>Data used for retrieval, grounding or reference.</summary>
    public const string Retrieval = "retrieval";

    /// <summary>Any other role.</summary>
    public const string Other = "other";
}

/// <summary>A dataset registered against an AI project with provenance and lifecycle status.</summary>
public sealed record AiDatasetRecord
{
    /// <summary>Gets the project-local dataset identifier (prefixed <c>ds_</c>).</summary>
    public required string Id { get; init; }

    /// <summary>Gets the owning project identifier.</summary>
    public required string ProjectId { get; init; }

    /// <summary>Gets the external resource reference describing provenance.</summary>
    public required AiResourceReference Resource { get; init; }

    /// <summary>Gets the dataset role, such as training, validation or test.</summary>
    public string Role { get; init; } = "";

    /// <summary>Gets the lifecycle status; one of <see cref="AiDatasetStatuses"/>.</summary>
    public string Status { get; init; } = AiDatasetStatuses.Referenced;

    /// <summary>Gets the resolved local path relative to the AI project root, when acquired.</summary>
    public string? LocalPath { get; init; }

    /// <summary>Gets notes about usage, licensing or preparation.</summary>
    public string? Notes { get; init; }

    /// <summary>Gets names of dataset splits, such as <c>train</c>, <c>validation</c> and <c>test</c>.</summary>
    public IReadOnlyList<string> Splits { get; init; } = [];

    /// <summary>Gets the UTC timestamp when the dataset was registered.</summary>
    public DateTimeOffset AddedAt { get; init; } = DateTimeOffset.UtcNow;

    /// <summary>Gets the UTC timestamp when the dataset record was last updated.</summary>
    public DateTimeOffset UpdatedAt { get; init; } = DateTimeOffset.UtcNow;

    /// <summary>Gets additional structured dataset metadata.</summary>
    public IReadOnlyDictionary<string, JsonElement> Metadata { get; init; } = new Dictionary<string, JsonElement>();
}

/// <summary>A frozen dataset reference captured by an experiment for reproducibility.</summary>
public sealed record AiDatasetReference
{
    /// <summary>Gets the project-local dataset identifier, when the dataset is registered in the project.</summary>
    public string? DatasetId { get; init; }

    /// <summary>Gets the external resource reference.</summary>
    public required AiResourceReference Resource { get; init; }

    /// <summary>Gets the dataset role in the experiment.</summary>
    public string? Role { get; init; }

    /// <summary>Gets the local path relative to the AI project root, when known.</summary>
    public string? LocalPath { get; init; }

    /// <summary>Gets the dataset status at the time the reference was captured.</summary>
    public string? Status { get; init; }

    /// <summary>Gets known dataset splits.</summary>
    public IReadOnlyList<string> Splits { get; init; } = [];

    /// <summary>Creates an experiment dataset reference from a registered dataset record.</summary>
    /// <param name="record">The dataset record to capture.</param>
    public static AiDatasetReference FromRecord(AiDatasetRecord record) => new()
    {
        DatasetId = record.Id,
        Resource = record.Resource,
        Role = string.IsNullOrWhiteSpace(record.Role) ? null : record.Role,
        LocalPath = record.LocalPath,
        Status = record.Status,
        Splits = record.Splits
    };
}
