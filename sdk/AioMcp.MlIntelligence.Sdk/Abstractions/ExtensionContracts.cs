using AioMcp.MlIntelligence.Sdk.Models;

namespace AioMcp.MlIntelligence.Sdk.Abstractions;

/// <summary>Base contract for every extension a specialist sub-plugin can register with the AI container.</summary>
public interface IAiExtension
{
    /// <summary>Gets the unique extension identifier within its kind.</summary>
    string Id { get; }

    /// <summary>Gets the human-readable extension name.</summary>
    string Name { get; }

    /// <summary>Gets a description of what the extension provides.</summary>
    string Description { get; }

    /// <summary>Gets the extension version.</summary>
    string Version { get; }
}

/// <summary>
/// Describes an AI discipline such as LLM development, computer vision or audio and speech.
/// </summary>
/// <remarks>
/// The root container ships only generic foundations. Specialist sub-plugins register disciplines
/// and contribute the category, capabilities, skills and templates that provide their depth.
/// </remarks>
public interface IAiDiscipline : IAiExtension
{
    /// <summary>Gets task category identifiers that group this discipline's contributions.</summary>
    IReadOnlyList<string> Categories { get; }

    /// <summary>Gets specialist skill identifiers the model should load for this discipline.</summary>
    IReadOnlyList<string> Skills { get; }

    /// <summary>Gets specialist capability identifiers that provide this discipline's executable depth.</summary>
    IReadOnlyList<string> Capabilities { get; }

    /// <summary>Gets discovery tags describing the discipline.</summary>
    IReadOnlyList<string> Tags { get; }
}

/// <summary>
/// Contributes project-level validation and default configuration for one or more AI disciplines.
/// </summary>
public interface IAiProjectProvider : IAiExtension
{
    /// <summary>Gets discipline identifiers this provider applies to; use <c>*</c> for all disciplines.</summary>
    IReadOnlyList<string> Disciplines { get; }

    /// <summary>Validates a project definition for the disciplines this provider serves.</summary>
    /// <param name="project">The candidate project definition.</param>
    /// <returns>The validation result.</returns>
    AiProjectValidationResult Validate(AiProject project);

    /// <summary>Returns default project configuration to merge into project metadata.</summary>
    /// <param name="disciplineId">The project's discipline identifier.</param>
    /// <returns>Configuration values to merge; empty when the provider contributes none.</returns>
    IReadOnlyDictionary<string, JsonElement> GetDefaultConfiguration(string disciplineId);
}

/// <summary>
/// A reusable project template that plans directories, files, configuration and extra lifecycle stages.
/// </summary>
/// <remarks>
/// Implementations must be side-effect free: <see cref="Plan"/> returns a plan and the root container
/// validates and applies it. This keeps templates testable and safe for path-escape checks.
/// </remarks>
public interface IAiProjectTemplate : IAiExtension
{
    /// <summary>Gets the discipline the template targets, or <c>*</c> for any discipline.</summary>
    string DisciplineId { get; }

    /// <summary>Gets the parameters accepted by the template.</summary>
    IReadOnlyList<AiTemplateParameter> Parameters { get; }

    /// <summary>Builds a scaffold plan for the requested values. Must not perform I/O.</summary>
    /// <param name="request">The project and parameter values.</param>
    /// <returns>The scaffold plan to apply.</returns>
    AiProjectTemplatePlan Plan(AiProjectTemplateRequest request);
}

/// <summary>Declares one provider's resource discovery capability.</summary>
public interface IAiResourceProvider : IAiExtension
{
    /// <summary>Gets resource kinds discovered by this provider, such as <c>hardware</c>, <c>accelerator</c> or <c>cluster</c>.</summary>
    IReadOnlyList<string> ResourceKinds { get; }

    /// <summary>Discovers the current resource snapshot.</summary>
    /// <param name="request">The discovery request.</param>
    /// <param name="cancellationToken">A token that cancels discovery.</param>
    /// <returns>The discovered snapshot.</returns>
    Task<AiResourceSnapshot> DiscoverAsync(AiResourceDiscoveryRequest request, CancellationToken cancellationToken);
}

/// <summary>
/// Implements an external AI resource API such as a model hub, dataset repository or paper index.
/// </summary>
/// <remarks>
/// The root container never implements vendor integrations itself; it normalizes search and
/// pagination through this contract. Providers should translate their native pagination into
/// <see cref="AiPaginationInfo"/> and may preserve provider-specific continuation values in
/// <see cref="AiPaginationInfo.ProviderContinuation"/>.
/// </remarks>
public interface IAiExternalApiProvider : IAiExtension
{
    /// <summary>Gets resource types this provider can search, such as <c>dataset</c> or <c>model</c>.</summary>
    IReadOnlyList<string> ResourceTypes { get; }

    /// <summary>Searches the external API and returns one normalized page of results.</summary>
    /// <param name="request">The search request including cursor and continuation values.</param>
    /// <param name="cancellationToken">A token that cancels the search.</param>
    /// <returns>The normalized search response.</returns>
    /// <exception cref="AiProviderException">Thrown when the provider reports an actionable failure.</exception>
    Task<AiSearchResponse> SearchAsync(AiSearchRequest request, CancellationToken cancellationToken);

    /// <summary>Retrieves detailed metadata for one external resource.</summary>
    /// <param name="request">The resource lookup request.</param>
    /// <param name="cancellationToken">A token that cancels the lookup.</param>
    /// <returns>The resource details, or <see langword="null"/> when the resource does not exist.</returns>
    /// <exception cref="AiProviderException">Thrown when the provider reports an actionable failure.</exception>
    Task<AiResourceDetails?> GetResourceAsync(AiResourceLookupRequest request, CancellationToken cancellationToken);
}

/// <summary>Registers or resolves model artifacts with provider-specific storage or conventions.</summary>
/// <remarks>
/// The root container has a built-in local file provider. Specialist plugins can register a provider
/// for specific artifact kinds (for example remote model stores or special export formats).
/// </remarks>
public interface IAiModelArtifactProvider : IAiExtension
{
    /// <summary>Gets artifact kinds handled by this provider; use <c>*</c> to handle every kind.</summary>
    IReadOnlyList<string> ArtifactKinds { get; }

    /// <summary>Registers or resolves the artifact described by the request.</summary>
    /// <param name="request">The registration request with project context.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>The registered artifact.</returns>
    Task<AiModelArtifact> RegisterAsync(AiArtifactRegistrationRequest request, CancellationToken cancellationToken);
}

/// <summary>Evaluates a model or experiment and reports metrics.</summary>
public interface IAiEvaluationProvider : IAiExtension
{
    /// <summary>Gets discipline identifiers served by this provider; use <c>*</c> for all disciplines.</summary>
    IReadOnlyList<string> Disciplines { get; }

    /// <summary>Gets metric names this provider typically reports.</summary>
    IReadOnlyList<string> Metrics { get; }

    /// <summary>Runs the evaluation.</summary>
    /// <param name="request">The evaluation request.</param>
    /// <param name="cancellationToken">A token that cancels the evaluation.</param>
    /// <returns>The evaluation result.</returns>
    Task<AiEvaluationResult> EvaluateAsync(AiEvaluationRequest request, CancellationToken cancellationToken);
}

/// <summary>Runs standardized benchmarks or performance measurements for a model or experiment.</summary>
public interface IAiBenchmarkProvider : IAiExtension
{
    /// <summary>Gets discipline identifiers served by this provider; use <c>*</c> for all disciplines.</summary>
    IReadOnlyList<string> Disciplines { get; }

    /// <summary>Gets benchmark names or suites this provider offers.</summary>
    IReadOnlyList<string> Benchmarks { get; }

    /// <summary>Runs the benchmark.</summary>
    /// <param name="request">The benchmark request.</param>
    /// <param name="cancellationToken">A token that cancels the benchmark.</param>
    /// <returns>The benchmark result.</returns>
    Task<AiBenchmarkResult> RunAsync(AiBenchmarkRequest request, CancellationToken cancellationToken);
}

/// <summary>
/// Future-facing deployment integration contract for cloud platforms, managed ML services and self-hosted inference.
/// </summary>
/// <remarks>
/// The root container defines this contract but does not implement any deployment provider.
/// Provisions must be supplied by future specialist or integration plugins.
/// </remarks>
public interface IAiDeploymentProvider : IAiExtension
{
    /// <summary>Gets deployment target kinds supported by this provider, such as <c>aws-sagemaker</c> or <c>kubernetes</c>.</summary>
    IReadOnlyList<string> Targets { get; }

    /// <summary>Provides practical guidance about whether a workload fits this provider's targets.</summary>
    /// <param name="request">The assessment request.</param>
    /// <param name="cancellationToken">A token that cancels the assessment.</param>
    /// <returns>The guidance.</returns>
    Task<AiDeploymentGuidance> AssessAsync(AiDeploymentAssessmentRequest request, CancellationToken cancellationToken);

    /// <summary>Creates or initiates a deployment.</summary>
    /// <param name="request">The deployment request.</param>
    /// <param name="cancellationToken">A token that cancels the request, not the deployment.</param>
    /// <returns>The created deployment.</returns>
    Task<AiDeployment> DeployAsync(AiDeploymentRequest request, CancellationToken cancellationToken);

    /// <summary>Retrieves the current status of a deployment.</summary>
    /// <param name="deploymentId">The deployment identifier.</param>
    /// <param name="cancellationToken">A token that cancels the status lookup.</param>
    /// <returns>The deployment status.</returns>
    Task<AiDeploymentStatus> GetStatusAsync(string deploymentId, CancellationToken cancellationToken);

    /// <summary>Requests cancellation or removal of a deployment.</summary>
    /// <param name="deploymentId">The deployment identifier.</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    Task CancelAsync(string deploymentId, CancellationToken cancellationToken);
}

/// <summary>
/// Observes events published by the root container, for example to export OpenTelemetry,
/// write experiment trackers or feed external dashboards.
/// </summary>
/// <remarks>
/// Implementations must return promptly and isolate their own failures; the container logs and
/// continues if an observer throws.
/// </remarks>
public interface IAiObservabilityProvider : IAiExtension
{
    /// <summary>Observes one event published by the root container.</summary>
    /// <param name="event">The published event.</param>
    /// <param name="cancellationToken">A token that cancels observation.</param>
    Task ObserveAsync(IAioEvent @event, CancellationToken cancellationToken);
}
