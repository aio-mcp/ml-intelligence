using AioMcp.MlIntelligence.Sdk.Abstractions;

namespace AioMcp.MlIntelligence.Sdk.Extensibility;

/// <summary>Stable names for the kinds of extension a specialist sub-plugin can register.</summary>
public static class AiExtensionKinds
{
    /// <summary>AI discipline metadata (<see cref="IAiDiscipline"/>).</summary>
    public const string Discipline = "discipline";

    /// <summary>AI framework or runtime metadata (<see cref="IAiFramework"/>).</summary>
    public const string Framework = "framework";

    /// <summary>Discipline-specific project validation and defaults (<see cref="IAiProjectProvider"/>).</summary>
    public const string ProjectProvider = "project-provider";

    /// <summary>Project scaffolding templates (<see cref="IAiProjectTemplate"/>).</summary>
    public const string ProjectTemplate = "project-template";

    /// <summary>Background training executors (<see cref="IAiTrainingJobExecutor"/>).</summary>
    public const string TrainingExecutor = "training-executor";

    /// <summary>Evaluation providers (<see cref="IAiEvaluationProvider"/>).</summary>
    public const string EvaluationProvider = "evaluation-provider";

    /// <summary>Benchmark providers (<see cref="IAiBenchmarkProvider"/>).</summary>
    public const string BenchmarkProvider = "benchmark-provider";

    /// <summary>Hardware and compute resource providers (<see cref="IAiResourceProvider"/>).</summary>
    public const string ResourceProvider = "resource-provider";

    /// <summary>Model artifact providers (<see cref="IAiModelArtifactProvider"/>).</summary>
    public const string ModelArtifactProvider = "model-artifact-provider";

    /// <summary>External API and resource search providers (<see cref="IAiExternalApiProvider"/>).</summary>
    public const string ExternalApiProvider = "external-api-provider";

    /// <summary>Deployment providers (<see cref="IAiDeploymentProvider"/>).</summary>
    public const string DeploymentProvider = "deployment-provider";

    /// <summary>Observability and telemetry export providers (<see cref="IAiObservabilityProvider"/>).</summary>
    public const string ObservabilityProvider = "observability-provider";
}

/// <summary>One registered extension with its kind and owning plugin identifier.</summary>
public sealed record AiRegisteredExtension
{
    /// <summary>Gets the extension kind; see <see cref="AiExtensionKinds"/>.</summary>
    public required string Kind { get; init; }

    /// <summary>Gets the identifier of the plugin that registered the extension, when supplied.</summary>
    public string? OwnerPluginId { get; init; }

    /// <summary>Gets the registered extension.</summary>
    public required IAiExtension Extension { get; init; }
}

/// <summary>
/// Registry through which specialist plugins contribute disciplines, templates, training executors,
/// providers and observability integrations to the root AI container.
/// </summary>
/// <remarks>
/// <para>
/// The default shared registry is <see cref="AiContainerExtensions.Shared"/>. Because the SDK
/// assembly is unified across plugin load contexts by the AIO MCP host, a sub-plugin can register
/// during <c>Configure</c> or <c>InitializeAsync</c> and the root container sees the registration
/// regardless of plugin load order.
/// </para>
/// <para>
/// Each registration targets a specific extension contract, for example
/// <see cref="Register(IAiDiscipline, string?)"/>. An implementation may only be registered under a
/// contract it implements.
/// </para>
/// <para>
/// Registering returns an <see cref="IDisposable"/> that unregisters the extension. Plugin
/// lifecycle code should dispose registrations during <c>DeactivateAsync</c>, or call
/// <see cref="UnregisterAll"/>, so reloaded plugins do not leave stale contributions.
/// </para>
/// </remarks>
public interface IAiExtensionRegistry
{
    /// <summary>Registers an AI discipline.</summary>
    /// <param name="extension">The discipline to register.</param>
    /// <param name="ownerPluginId">The identifier of the registering plugin, when known.</param>
    /// <returns>A token that unregisters the discipline when disposed.</returns>
    IDisposable Register(IAiDiscipline extension, string? ownerPluginId = null);

    /// <summary>Registers an AI framework or runtime (for example PyTorch, TensorFlow, ONNX or a vendor framework).</summary>
    /// <param name="extension">The framework to register.</param>
    /// <param name="ownerPluginId">The identifier of the registering plugin, when known.</param>
    /// <returns>A token that unregisters the framework when disposed.</returns>
    IDisposable Register(IAiFramework extension, string? ownerPluginId = null);

    /// <summary>Registers a discipline project provider.</summary>
    /// <param name="extension">The provider to register.</param>
    /// <param name="ownerPluginId">The identifier of the registering plugin, when known.</param>
    /// <returns>A token that unregisters the provider when disposed.</returns>
    IDisposable Register(IAiProjectProvider extension, string? ownerPluginId = null);

    /// <summary>Registers a project template.</summary>
    /// <param name="extension">The template to register.</param>
    /// <param name="ownerPluginId">The identifier of the registering plugin, when known.</param>
    /// <returns>A token that unregisters the template when disposed.</returns>
    IDisposable Register(IAiProjectTemplate extension, string? ownerPluginId = null);

    /// <summary>Registers a training job executor.</summary>
    /// <param name="extension">The executor to register.</param>
    /// <param name="ownerPluginId">The identifier of the registering plugin, when known.</param>
    /// <returns>A token that unregisters the executor when disposed.</returns>
    IDisposable Register(IAiTrainingJobExecutor extension, string? ownerPluginId = null);

    /// <summary>Registers an evaluation provider.</summary>
    /// <param name="extension">The provider to register.</param>
    /// <param name="ownerPluginId">The identifier of the registering plugin, when known.</param>
    /// <returns>A token that unregisters the provider when disposed.</returns>
    IDisposable Register(IAiEvaluationProvider extension, string? ownerPluginId = null);

    /// <summary>Registers a benchmark provider.</summary>
    /// <param name="extension">The provider to register.</param>
    /// <param name="ownerPluginId">The identifier of the registering plugin, when known.</param>
    /// <returns>A token that unregisters the provider when disposed.</returns>
    IDisposable Register(IAiBenchmarkProvider extension, string? ownerPluginId = null);

    /// <summary>Registers a hardware or compute resource provider.</summary>
    /// <param name="extension">The provider to register.</param>
    /// <param name="ownerPluginId">The identifier of the registering plugin, when known.</param>
    /// <returns>A token that unregisters the provider when disposed.</returns>
    IDisposable Register(IAiResourceProvider extension, string? ownerPluginId = null);

    /// <summary>Registers a model artifact provider.</summary>
    /// <param name="extension">The provider to register.</param>
    /// <param name="ownerPluginId">The identifier of the registering plugin, when known.</param>
    /// <returns>A token that unregisters the provider when disposed.</returns>
    IDisposable Register(IAiModelArtifactProvider extension, string? ownerPluginId = null);

    /// <summary>Registers an external API resource provider.</summary>
    /// <param name="extension">The provider to register.</param>
    /// <param name="ownerPluginId">The identifier of the registering plugin, when known.</param>
    /// <returns>A token that unregisters the provider when disposed.</returns>
    IDisposable Register(IAiExternalApiProvider extension, string? ownerPluginId = null);

    /// <summary>Registers a deployment provider.</summary>
    /// <param name="extension">The provider to register.</param>
    /// <param name="ownerPluginId">The identifier of the registering plugin, when known.</param>
    /// <returns>A token that unregisters the provider when disposed.</returns>
    IDisposable Register(IAiDeploymentProvider extension, string? ownerPluginId = null);

    /// <summary>Registers an observability provider.</summary>
    /// <param name="extension">The provider to register.</param>
    /// <param name="ownerPluginId">The identifier of the registering plugin, when known.</param>
    /// <returns>A token that unregisters the provider when disposed.</returns>
    IDisposable Register(IAiObservabilityProvider extension, string? ownerPluginId = null);

    /// <summary>Unregisters one extension by identifier.</summary>
    /// <typeparam name="TExtension">The contract interface type.</typeparam>
    /// <param name="extensionId">The extension identifier.</param>
    /// <returns><see langword="true"/> when a registration was removed.</returns>
    bool Unregister<TExtension>(string extensionId)
        where TExtension : class, IAiExtension;

    /// <summary>Removes every extension registered by the specified owning plugin.</summary>
    /// <param name="ownerPluginId">The plugin identifier supplied at registration.</param>
    /// <returns>The number of registrations removed.</returns>
    int UnregisterAll(string ownerPluginId);

    /// <summary>Returns all registered extensions for a contract.</summary>
    /// <typeparam name="TExtension">The contract interface type.</typeparam>
    /// <returns>A snapshot list in registration order.</returns>
    IReadOnlyList<TExtension> GetAll<TExtension>()
        where TExtension : class, IAiExtension;

    /// <summary>Finds one registered extension by identifier, using ordinal case-insensitive comparison.</summary>
    /// <typeparam name="TExtension">The contract interface type.</typeparam>
    /// <param name="extensionId">The extension identifier.</param>
    /// <returns>The matching extension, or <see langword="null"/> when not registered.</returns>
    TExtension? Find<TExtension>(string extensionId)
        where TExtension : class, IAiExtension;

    /// <summary>Returns a snapshot of every registered extension across all kinds.</summary>
    /// <returns>The registered extensions with kind and owner information.</returns>
    IReadOnlyList<AiRegisteredExtension> Snapshot();
}

/// <summary>Default thread-safe in-memory implementation of <see cref="IAiExtensionRegistry"/>.</summary>
public sealed class AiExtensionRegistry : IAiExtensionRegistry
{
    private static readonly (Type Contract, string Kind)[] KindMap =
    [
        (typeof(IAiDiscipline), AiExtensionKinds.Discipline),
        (typeof(IAiFramework), AiExtensionKinds.Framework),
        (typeof(IAiProjectProvider), AiExtensionKinds.ProjectProvider),
        (typeof(IAiProjectTemplate), AiExtensionKinds.ProjectTemplate),
        (typeof(IAiTrainingJobExecutor), AiExtensionKinds.TrainingExecutor),
        (typeof(IAiEvaluationProvider), AiExtensionKinds.EvaluationProvider),
        (typeof(IAiBenchmarkProvider), AiExtensionKinds.BenchmarkProvider),
        (typeof(IAiResourceProvider), AiExtensionKinds.ResourceProvider),
        (typeof(IAiModelArtifactProvider), AiExtensionKinds.ModelArtifactProvider),
        (typeof(IAiExternalApiProvider), AiExtensionKinds.ExternalApiProvider),
        (typeof(IAiDeploymentProvider), AiExtensionKinds.DeploymentProvider),
        (typeof(IAiObservabilityProvider), AiExtensionKinds.ObservabilityProvider)
    ];

    private readonly object _gate = new();
    private readonly Dictionary<Type, List<Registration>> _registrations = [];

    /// <inheritdoc />
    public IDisposable Register(IAiDiscipline extension, string? ownerPluginId = null) =>
        RegisterCore(extension, ownerPluginId);

    /// <inheritdoc />
    public IDisposable Register(IAiFramework extension, string? ownerPluginId = null) =>
        RegisterCore(extension, ownerPluginId);

    /// <inheritdoc />
    public IDisposable Register(IAiProjectProvider extension, string? ownerPluginId = null) =>
        RegisterCore(extension, ownerPluginId);

    /// <inheritdoc />
    public IDisposable Register(IAiProjectTemplate extension, string? ownerPluginId = null) =>
        RegisterCore(extension, ownerPluginId);

    /// <inheritdoc />
    public IDisposable Register(IAiTrainingJobExecutor extension, string? ownerPluginId = null) =>
        RegisterCore(extension, ownerPluginId);

    /// <inheritdoc />
    public IDisposable Register(IAiEvaluationProvider extension, string? ownerPluginId = null) =>
        RegisterCore(extension, ownerPluginId);

    /// <inheritdoc />
    public IDisposable Register(IAiBenchmarkProvider extension, string? ownerPluginId = null) =>
        RegisterCore(extension, ownerPluginId);

    /// <inheritdoc />
    public IDisposable Register(IAiResourceProvider extension, string? ownerPluginId = null) =>
        RegisterCore(extension, ownerPluginId);

    /// <inheritdoc />
    public IDisposable Register(IAiModelArtifactProvider extension, string? ownerPluginId = null) =>
        RegisterCore(extension, ownerPluginId);

    /// <inheritdoc />
    public IDisposable Register(IAiExternalApiProvider extension, string? ownerPluginId = null) =>
        RegisterCore(extension, ownerPluginId);

    /// <inheritdoc />
    public IDisposable Register(IAiDeploymentProvider extension, string? ownerPluginId = null) =>
        RegisterCore(extension, ownerPluginId);

    /// <inheritdoc />
    public IDisposable Register(IAiObservabilityProvider extension, string? ownerPluginId = null) =>
        RegisterCore(extension, ownerPluginId);

    /// <inheritdoc />
    public bool Unregister<TExtension>(string extensionId)
        where TExtension : class, IAiExtension
    {
        if (string.IsNullOrWhiteSpace(extensionId))
        {
            return false;
        }

        lock (_gate)
        {
            return RemoveByIdLocked(typeof(TExtension), extensionId);
        }
    }

    /// <inheritdoc />
    public int UnregisterAll(string ownerPluginId)
    {
        if (string.IsNullOrWhiteSpace(ownerPluginId))
        {
            return 0;
        }

        var removed = 0;
        lock (_gate)
        {
            foreach (var list in _registrations.Values)
            {
                removed += list.RemoveAll(item =>
                    string.Equals(item.OwnerPluginId, ownerPluginId, StringComparison.OrdinalIgnoreCase));
            }
        }

        return removed;
    }

    /// <inheritdoc />
    public IReadOnlyList<TExtension> GetAll<TExtension>()
        where TExtension : class, IAiExtension
    {
        lock (_gate)
        {
            return _registrations.TryGetValue(typeof(TExtension), out var list)
                ? list.Select(item => (TExtension)item.Extension).ToList()
                : [];
        }
    }

    /// <inheritdoc />
    public TExtension? Find<TExtension>(string extensionId)
        where TExtension : class, IAiExtension
    {
        if (string.IsNullOrWhiteSpace(extensionId))
        {
            return null;
        }

        lock (_gate)
        {
            return _registrations.TryGetValue(typeof(TExtension), out var list)
                ? list.FirstOrDefault(item =>
                        string.Equals(item.Extension.Id, extensionId, StringComparison.OrdinalIgnoreCase))
                    is { } match
                    ? (TExtension)match.Extension
                    : null
                : null;
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<AiRegisteredExtension> Snapshot()
    {
        lock (_gate)
        {
            var result = new List<AiRegisteredExtension>();
            foreach (var (contract, kind) in KindMap)
            {
                if (!_registrations.TryGetValue(contract, out var list))
                {
                    continue;
                }

                result.AddRange(list.Select(item => new AiRegisteredExtension
                {
                    Kind = kind,
                    OwnerPluginId = item.OwnerPluginId,
                    Extension = item.Extension
                }));
            }

            return result;
        }
    }

    private IDisposable RegisterCore<TContract>(TContract extension, string? ownerPluginId)
        where TContract : class, IAiExtension
    {
        ArgumentNullException.ThrowIfNull(extension);

        if (string.IsNullOrWhiteSpace(extension.Id))
        {
            throw new InvalidOperationException(
                $"Extension of type '{typeof(TContract).Name}' must declare a non-empty Id.");
        }

        var contract = typeof(TContract);
        var registration = new Registration(extension, NormalizeOwner(ownerPluginId));
        lock (_gate)
        {
            if (!_registrations.TryGetValue(contract, out var list))
            {
                list = [];
                _registrations[contract] = list;
            }

            var duplicate = list.FirstOrDefault(item =>
                string.Equals(item.Extension.Id, extension.Id, StringComparison.OrdinalIgnoreCase));
            if (duplicate is not null)
            {
                throw new InvalidOperationException(
                    $"An extension with id '{extension.Id}' is already registered for '{ContractName(contract)}'" +
                    (duplicate.OwnerPluginId is null ? "." : $" by plugin '{duplicate.OwnerPluginId}'."));
            }

            list.Add(registration);
        }

        return new RegistrationToken(this, contract, registration);
    }

    private void Remove(Type contract, Registration registration)
    {
        lock (_gate)
        {
            if (_registrations.TryGetValue(contract, out var list))
            {
                list.Remove(registration);
            }
        }
    }

    private bool RemoveByIdLocked(Type contract, string extensionId)
    {
        if (!_registrations.TryGetValue(contract, out var list))
        {
            return false;
        }

        var index = list.FindIndex(item =>
            string.Equals(item.Extension.Id, extensionId, StringComparison.OrdinalIgnoreCase));
        if (index < 0)
        {
            return false;
        }

        list.RemoveAt(index);
        return true;
    }

    private static string? NormalizeOwner(string? ownerPluginId) =>
        string.IsNullOrWhiteSpace(ownerPluginId) ? null : ownerPluginId.Trim();

    private static string ContractName(Type contract) =>
        KindMap.FirstOrDefault(item => item.Contract == contract).Kind ?? contract.Name;

    private sealed record Registration(IAiExtension Extension, string? OwnerPluginId);

    private sealed class RegistrationToken(AiExtensionRegistry registry, Type contract, Registration registration) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                registry.Remove(contract, registration);
            }
        }
    }
}

/// <summary>
/// Process-wide shared extension registry used by the root AI container and specialist sub-plugins.
/// </summary>
/// <remarks>
/// Tests and isolated hosts can construct their own <see cref="AiExtensionRegistry"/> instead of
/// using the shared instance. The root plugin accepts an injected registry internally.
/// </remarks>
public static class AiContainerExtensions
{
    /// <summary>Gets the process-wide registry shared across AIO MCP plugin load contexts.</summary>
    public static IAiExtensionRegistry Shared { get; } = new AiExtensionRegistry();
}
