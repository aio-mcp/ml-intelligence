using System.Text.Json;
using AioMcp.MlIntelligence.Sdk;
using AIO.Sdk.Capabilities;
using AioMcp.MlIntelligence.Sdk.Eventing;
using AioMcp.MlIntelligence.Sdk.Models;
using AioMcp.Plugins.MlIntelligence.Runtime;

namespace AioMcp.Plugins.MlIntelligence.Capabilities;

internal sealed class DatasetAddCapability : AiCapabilityBase
{
    public override CapabilityDescriptor Describe() => new()
    {
        Id = CapabilityIds.DatasetAdd,
        Name = "Register Dataset Reference",
        Description =
            "Registers an external dataset reference (provider, external identifier, version, location, access requirements) in an AI project with provenance and role. " +
            "Does not download data; specialist plugins or the user acquire it, then record progress with ai.dataset.status.set. Emits ai.dataset.discovered (and ai.dataset.acquired when status is 'acquired').",
        Tags = ["ai", "dataset", "provenance", "resource", "discover", "register"],
        Categories = ["ai.development", "ai.development.fundamentals"],
        Inputs = ["dataset-reference"],
        Outputs = ["dataset-record"],
        Skills = ["ai-dataset-quality"],
        InputSchema = Schema("""
        {
          "type": "object",
          "required": ["resource"],
          "properties": {
            "projectPath": { "type": "string", "default": "." },
            "resource": {
              "type": "object",
              "required": ["provider", "resourceType", "externalId"],
              "properties": {
                "provider": { "type": "string" },
                "resourceType": { "type": "string", "default": "dataset" },
                "externalId": { "type": "string" },
                "version": { "type": "string" },
                "title": { "type": "string" },
                "description": { "type": "string" },
                "location": { "type": "string" },
                "access": { "type": "object", "properties": { "requiresAuthentication": { "type": "boolean" }, "requiresLicenseAcceptance": { "type": "boolean" }, "license": { "type": "string" }, "licenseUrl": { "type": "string" }, "notes": { "type": "string" } } },
                "metadata": { "type": "object" }
              }
            },
            "role": { "type": "string", "enum": ["training", "validation", "test", "unlabelled", "retrieval", "other"] },
            "status": { "type": "string", "enum": ["referenced", "acquired"], "default": "referenced" },
            "localPath": { "type": "string", "description": "Location relative to the AI project root, when acquired." },
            "splits": { "type": "array", "items": { "type": "string" } },
            "notes": { "type": "string" },
            "metadata": { "type": "object" }
          }
        }
        """),
        Permissions = [AioPermission.FileSystemRead, AioPermission.FileSystemWrite]
    };

    protected override async Task<CapabilityResult> ExecuteCoreAsync(MlIntelligenceRuntime runtime, CapabilityInvocation invocation, CancellationToken cancellationToken)
    {
        var paths = runtime.Projects.ResolvePaths(invocation.GetStringArgument("projectPath"));
        var project = await runtime.Projects.LoadAsync(paths, cancellationToken).ConfigureAwait(false);
        var resource = OptionalObject<AiResourceReference>(invocation, "resource")
            ?? throw new AiCapabilityException(AiErrorCodes.InvalidArguments, "Argument 'resource' is required and must be an object describing the dataset.");
        if (string.IsNullOrWhiteSpace(resource.Provider) || string.IsNullOrWhiteSpace(resource.ResourceType) || string.IsNullOrWhiteSpace(resource.ExternalId))
        {
            throw new AiCapabilityException(AiErrorCodes.InvalidArguments, "Resource 'provider', 'resourceType' and 'externalId' are required.");
        }

        var role = OptionalString(invocation, "role");
        if (role is not null)
        {
            role = RequireOneOf(role, [AiDatasetRoles.Training, AiDatasetRoles.Validation, AiDatasetRoles.Test, AiDatasetRoles.Unlabelled, AiDatasetRoles.Retrieval, AiDatasetRoles.Other], "role");
        }

        var status = RequireOneOf(OptionalString(invocation, "status") ?? AiDatasetStatuses.Referenced, [AiDatasetStatuses.Referenced, AiDatasetStatuses.Acquired], "status");
        var localPath = OptionalString(invocation, "localPath");
        if (localPath is not null)
        {
            localPath = paths.NormalizeRelative(localPath, "localPath");
        }

        var metadata = OptionalObjectMap(invocation, "metadata");
        var splits = OptionalStringList(invocation, "splits");
        var notes = OptionalString(invocation, "notes");
        var now = DateTimeOffset.UtcNow;

        var record = await runtime.Datasets.UpdateAsync(paths, datasets =>
        {
            var duplicate = datasets.FirstOrDefault(item =>
                string.Equals(item.Resource.Provider, resource.Provider, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(item.Resource.ResourceType, resource.ResourceType, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(item.Resource.ExternalId, resource.ExternalId, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(item.Resource.Version ?? "", resource.Version ?? "", StringComparison.OrdinalIgnoreCase));
            if (duplicate is not null)
            {
                throw new AiCapabilityException(
                    AiErrorCodes.DatasetAlreadyRegistered,
                    $"An equivalent dataset is already registered as '{duplicate.Id}' ({duplicate.Resource.Provider}:{duplicate.Resource.ExternalId}). Use ai.dataset.status.set to update it.");
            }

            var created = new AiDatasetRecord
            {
                Id = AiIdentifiers.NewId("ds_"),
                ProjectId = project.Id,
                Resource = resource,
                Role = role ?? "",
                Status = status,
                LocalPath = localPath,
                Notes = notes,
                Splits = splits,
                Metadata = metadata,
                AddedAt = now,
                UpdatedAt = now
            };
            datasets.Add(created);
            return created;
        }, cancellationToken).ConfigureAwait(false);

        await runtime.Events.PublishAsync(new AiDatasetDiscoveredEvent
        {
            SourcePluginId = AiContainerSdkInfo.RootPluginId,
            ProjectId = project.Id,
            DatasetId = record.Id,
            Resource = record.Resource
        }, paths.RootPath, cancellationToken).ConfigureAwait(false);

        if (record.Status == AiDatasetStatuses.Acquired)
        {
            await runtime.Events.PublishAsync(new AiDatasetAcquiredEvent
            {
                SourcePluginId = AiContainerSdkInfo.RootPluginId,
                ProjectId = project.Id,
                DatasetId = record.Id,
                Resource = record.Resource,
                LocalPath = record.LocalPath
            }, paths.RootPath, cancellationToken).ConfigureAwait(false);
        }

        return CapabilityResult.Ok(new { dataset = record, projectId = project.Id, path = paths.RelativePath });
    }
}

internal sealed class DatasetStatusSetCapability : AiCapabilityBase
{
    public override CapabilityDescriptor Describe() => new()
    {
        Id = CapabilityIds.DatasetStatusSet,
        Name = "Update Dataset Status",
        Description =
            "Records dataset acquisition or preprocessing progress: acquired (emits ai.dataset.acquired), preparing (ai.dataset.preprocessing.started), " +
            "prepared (ai.dataset.preprocessing.completed), failed or referenced. Use after a specialist plugin or the user actually performs the work.",
        Tags = ["ai", "dataset", "status", "acquired", "preprocessing", "lifecycle"],
        Categories = ["ai.development", "ai.development.fundamentals"],
        Inputs = ["dataset-update"],
        Outputs = ["dataset-record"],
        Skills = ["ai-dataset-quality"],
        InputSchema = Schema("""
        {
          "type": "object",
          "required": ["datasetId", "status"],
          "properties": {
            "projectPath": { "type": "string", "default": "." },
            "datasetId": { "type": "string" },
            "status": { "type": "string", "enum": ["referenced", "acquired", "preparing", "prepared", "failed"] },
            "localPath": { "type": "string", "description": "Location relative to the AI project root." },
            "notes": { "type": "string" },
            "description": { "type": "string", "description": "Preprocessing description when status is 'preparing'." },
            "summary": { "type": "string", "description": "Preprocessing summary when status is 'prepared'." },
            "metadata": { "type": "object", "description": "Merged into the dataset metadata." }
          }
        }
        """),
        Permissions = [AioPermission.FileSystemRead, AioPermission.FileSystemWrite]
    };

    protected override async Task<CapabilityResult> ExecuteCoreAsync(MlIntelligenceRuntime runtime, CapabilityInvocation invocation, CancellationToken cancellationToken)
    {
        var paths = runtime.Projects.ResolvePaths(invocation.GetStringArgument("projectPath"));
        var project = await runtime.Projects.LoadAsync(paths, cancellationToken).ConfigureAwait(false);
        var datasetId = RequireString(invocation, "datasetId");
        var status = RequireOneOf(RequireString(invocation, "status"), AiDatasetStatuses.All, "status");
        var localPath = OptionalString(invocation, "localPath");
        if (localPath is not null)
        {
            localPath = paths.NormalizeRelative(localPath, "localPath");
        }

        var notes = OptionalString(invocation, "notes");
        var description = OptionalString(invocation, "description");
        var summary = OptionalString(invocation, "summary");
        var metadata = OptionalObjectMap(invocation, "metadata");
        var now = DateTimeOffset.UtcNow;
        var result = await runtime.Datasets.UpdateAsync(paths, datasets =>
        {
            var index = datasets.FindIndex(item => string.Equals(item.Id, datasetId, StringComparison.OrdinalIgnoreCase));
            if (index < 0)
            {
                throw new AiCapabilityException(
                    AiErrorCodes.DatasetNotFound,
                    $"Dataset '{datasetId}' was not found in project '{paths.RelativePath}'. Use ai.dataset.list to see registered datasets.");
            }

            var previous = datasets[index];
            var mergedMetadata = previous.Metadata.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
            foreach (var pair in metadata)
            {
                mergedMetadata[pair.Key] = pair.Value;
            }

            var updated = previous with
            {
                Status = status,
                LocalPath = localPath ?? previous.LocalPath,
                Notes = notes ?? previous.Notes,
                Metadata = mergedMetadata,
                UpdatedAt = now
            };
            datasets[index] = updated;
            return (Updated: updated, PreviousStatus: previous.Status, Changed: !string.Equals(previous.Status, status, StringComparison.OrdinalIgnoreCase));
        }, cancellationToken).ConfigureAwait(false);

        var updated = result.Updated;
        if (status == AiDatasetStatuses.Acquired && result.Changed)
        {
            await runtime.Events.PublishAsync(new AiDatasetAcquiredEvent
            {
                SourcePluginId = AiContainerSdkInfo.RootPluginId,
                ProjectId = project.Id,
                DatasetId = updated.Id,
                Resource = updated.Resource,
                LocalPath = updated.LocalPath
            }, paths.RootPath, cancellationToken).ConfigureAwait(false);
        }
        else if (status == AiDatasetStatuses.Preparing && result.Changed)
        {
            await runtime.Events.PublishAsync(new AiDatasetPreprocessingStartedEvent
            {
                SourcePluginId = AiContainerSdkInfo.RootPluginId,
                ProjectId = project.Id,
                DatasetId = updated.Id,
                Description = description
            }, paths.RootPath, cancellationToken).ConfigureAwait(false);
        }
        else if (status == AiDatasetStatuses.Prepared && result.Changed)
        {
            await runtime.Events.PublishAsync(new AiDatasetPreprocessingCompletedEvent
            {
                SourcePluginId = AiContainerSdkInfo.RootPluginId,
                ProjectId = project.Id,
                DatasetId = updated.Id,
                Summary = summary,
                Metadata = updated.Metadata
            }, paths.RootPath, cancellationToken).ConfigureAwait(false);
        }

        var warnings = new List<string>();
        if (!result.Changed)
        {
            warnings.Add($"Dataset '{datasetId}' was already in status '{status}'.");
        }

        if (status == AiDatasetStatuses.Prepared && summary is null)
        {
            warnings.Add("No summary was supplied for the completed preprocessing.");
        }

        return CapabilityResult.Ok(new
        {
            dataset = updated,
            previousStatus = result.PreviousStatus,
            changed = result.Changed,
            warnings
        }, warnings);
    }
}

internal sealed class DatasetListCapability : AiCapabilityBase
{
    public override CapabilityDescriptor Describe() => new()
    {
        Id = CapabilityIds.DatasetList,
        Name = "List Project Datasets",
        Description = "Lists dataset references registered in an AI project, optionally filtered by status or role.",
        Tags = ["ai", "dataset", "list", "provenance"],
        Categories = ["ai.development", "ai.development.fundamentals"],
        Inputs = ["project-path"],
        Outputs = ["dataset-list"],
        InputSchema = Schema("""
        {
          "type": "object",
          "properties": {
            "projectPath": { "type": "string", "default": "." },
            "status": { "type": "string", "enum": ["referenced", "acquired", "preparing", "prepared", "failed"] },
            "role": { "type": "string", "enum": ["training", "validation", "test", "unlabelled", "retrieval", "other"] }
          }
        }
        """),
        Permissions = [AioPermission.FileSystemRead]
    };

    protected override async Task<CapabilityResult> ExecuteCoreAsync(MlIntelligenceRuntime runtime, CapabilityInvocation invocation, CancellationToken cancellationToken)
    {
        var paths = runtime.Projects.ResolvePaths(invocation.GetStringArgument("projectPath"));
        var project = await runtime.Projects.LoadAsync(paths, cancellationToken).ConfigureAwait(false);
        var status = OptionalString(invocation, "status");
        var role = OptionalString(invocation, "role");
        var all = await runtime.Datasets.ListAsync(paths, cancellationToken).ConfigureAwait(false);
        var datasets = all
            .Where(item => status is null || string.Equals(item.Status, status, StringComparison.OrdinalIgnoreCase))
            .Where(item => role is null || string.Equals(item.Role, role, StringComparison.OrdinalIgnoreCase))
            .ToList();
        return CapabilityResult.Ok(new { projectId = project.Id, datasets, count = datasets.Count });
    }
}
