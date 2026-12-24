using AioMcp.MlIntelligence.Sdk;
using AioMcp.MlIntelligence.Sdk.Abstractions;
using AioMcp.MlIntelligence.Sdk.Eventing;
using AioMcp.MlIntelligence.Sdk.Extensibility;
using AioMcp.MlIntelligence.Sdk.Models;

namespace AioMcp.Plugins.MlIntelligence.Runtime;

/// <summary>
/// Registers model artifacts with the built-in local file provider or a specialist
/// <see cref="IAiModelArtifactProvider"/> and persists the project artifact index.
/// </summary>
internal sealed class ArtifactStore
{
    public const string LocalProviderId = "aio.ml-intelligence.local-artifacts";

    private readonly KeyedLock _locks = new();
    private readonly IAiExtensionRegistry _registry;
    private readonly AiEventPublisher _events;

    public ArtifactStore(IAiExtensionRegistry registry, AiEventPublisher events)
    {
        _registry = registry;
        _events = events;
    }

    public async Task<IReadOnlyList<AiModelArtifact>> ListAsync(AiProjectPaths paths, CancellationToken cancellationToken)
    {
        using var lease = await _locks.AcquireAsync(paths.ArtifactsIndexFile, cancellationToken).ConfigureAwait(false);
        return await LoadUnlockedAsync(paths, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Registers an artifact, persists it and (by default) publishes <c>ai.artifact.registered</c>.</summary>
    public async Task<AiModelArtifact> RegisterAsync(
        AiProjectPaths paths,
        string projectId,
        AiModelArtifactRegistration registration,
        string? experimentId,
        string? jobId,
        CancellationToken cancellationToken,
        bool emitEvent = true)
    {
        if (string.IsNullOrWhiteSpace(registration.Kind))
        {
            throw new AiCapabilityException(AiErrorCodes.InvalidArguments, "Artifact kind is required.");
        }

        if (string.IsNullOrWhiteSpace(registration.Path))
        {
            throw new AiCapabilityException(AiErrorCodes.InvalidArguments, "Artifact path is required.");
        }

        AiModelArtifact artifact;
        var provider = _registry.GetAll<IAiModelArtifactProvider>().FirstOrDefault(candidate =>
            candidate.ArtifactKinds.Any(kind =>
                kind == "*" || string.Equals(kind, registration.Kind, StringComparison.OrdinalIgnoreCase)));

        if (provider is not null)
        {
            try
            {
                var resolved = await provider.RegisterAsync(new AiArtifactRegistrationRequest
                {
                    ProjectId = projectId,
                    ProjectRootPath = paths.RootPath,
                    ExperimentId = experimentId,
                    TrainingJobId = jobId,
                    Registration = registration
                }, cancellationToken).ConfigureAwait(false);
                if (resolved is null)
                {
                    throw new AiCapabilityException(AiErrorCodes.ProviderFailed, $"Artifact provider '{provider.Id}' returned no artifact for '{registration.Path}'.");
                }

                artifact = resolved with
                {
                    Id = string.IsNullOrWhiteSpace(resolved.Id) ? AiIdentifiers.NewId("art_") : resolved.Id,
                    ProjectId = projectId,
                    ExperimentId = resolved.ExperimentId ?? experimentId,
                    TrainingJobId = resolved.TrainingJobId ?? jobId,
                    Kind = string.IsNullOrWhiteSpace(resolved.Kind) ? registration.Kind : resolved.Kind,
                    Name = string.IsNullOrWhiteSpace(resolved.Name) ? registration.Name ?? registration.Path : resolved.Name,
                    Path = string.IsNullOrWhiteSpace(resolved.Path) ? registration.Path : resolved.Path,
                    ProviderId = string.IsNullOrWhiteSpace(resolved.ProviderId) ? provider.Id : resolved.ProviderId,
                    CreatedAt = resolved.CreatedAt == default ? DateTimeOffset.UtcNow : resolved.CreatedAt
                };
            }
            catch (AiProviderException ex)
            {
                throw new AiCapabilityException(ex.ErrorCode, $"Artifact provider '{provider.Id}' failed: {ex.Message}");
            }
        }
        else
        {
            artifact = RegisterLocal(paths, projectId, registration, experimentId, jobId);
        }

        using (var lease = await _locks.AcquireAsync(paths.ArtifactsIndexFile, cancellationToken).ConfigureAwait(false))
        {
            var artifacts = await LoadUnlockedAsync(paths, cancellationToken).ConfigureAwait(false);
            var existingIndex = artifacts.FindIndex(item => string.Equals(item.Id, artifact.Id, StringComparison.OrdinalIgnoreCase));
            if (existingIndex >= 0)
            {
                artifacts[existingIndex] = artifact;
            }
            else
            {
                artifacts.Add(artifact);
            }

            await AtomicFile.WriteJsonAsync(paths.ArtifactsIndexFile, new ArtifactIndex { Artifacts = artifacts }, cancellationToken).ConfigureAwait(false);
        }

        if (emitEvent)
        {
            await _events.PublishAsync(new AiArtifactRegisteredEvent
            {
                SourcePluginId = AiContainerSdkInfo.RootPluginId,
                ProjectId = projectId,
                ExperimentId = artifact.ExperimentId,
                TrainingJobId = artifact.TrainingJobId,
                Artifact = artifact
            }, paths.RootPath, cancellationToken).ConfigureAwait(false);
        }

        return artifact;
    }

    private static AiModelArtifact RegisterLocal(
        AiProjectPaths paths,
        string projectId,
        AiModelArtifactRegistration registration,
        string? experimentId,
        string? jobId)
    {
        var full = paths.ResolveInsideRoot(registration.Path, "path");
        var isDirectory = Directory.Exists(full);
        var isFile = File.Exists(full);
        if (!isDirectory && !isFile)
        {
            throw new AiCapabilityException(
                AiErrorCodes.ArtifactNotFound,
                $"Artifact path '{registration.Path}' does not exist inside AI project '{paths.RelativePath}'. Create the artifact before registering it.");
        }

        var relative = paths.ToRelative(full);
        if (relative == ".")
        {
            throw new AiCapabilityException(AiErrorCodes.InvalidArguments, "Artifact path must name a file or directory inside the AI project, not the project root.");
        }

        long? sizeBytes = isDirectory ? null : new FileInfo(full).Length;
        var name = string.IsNullOrWhiteSpace(registration.Name)
            ? Path.GetFileName(relative.TrimEnd('/'))
            : registration.Name.Trim();

        return new AiModelArtifact
        {
            Id = AiIdentifiers.NewId("art_"),
            ProjectId = projectId,
            ExperimentId = experimentId,
            TrainingJobId = jobId,
            Kind = registration.Kind.Trim(),
            Name = name,
            Path = relative,
            Format = registration.Format,
            SizeBytes = sizeBytes,
            IsDirectory = isDirectory,
            ProviderId = LocalProviderId,
            Notes = registration.Notes,
            Metadata = registration.Metadata,
            CreatedAt = DateTimeOffset.UtcNow
        };
    }

    private static async Task<List<AiModelArtifact>> LoadUnlockedAsync(AiProjectPaths paths, CancellationToken cancellationToken)
    {
        var index = await AtomicFile.ReadJsonAsync<ArtifactIndex>(paths.ArtifactsIndexFile, cancellationToken).ConfigureAwait(false);
        return index?.Artifacts ?? [];
    }

    private sealed class ArtifactIndex
    {
        public List<AiModelArtifact> Artifacts { get; set; } = [];
    }
}
