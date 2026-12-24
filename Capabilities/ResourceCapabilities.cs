using AioMcp.MlIntelligence.Sdk;
using AioMcp.MlIntelligence.Sdk.Abstractions;
using AIO.Sdk.Capabilities;
using AioMcp.MlIntelligence.Sdk.Models;
using AioMcp.Plugins.MlIntelligence.Runtime;

namespace AioMcp.Plugins.MlIntelligence.Capabilities;

internal sealed class ResourceSearchCapability : AiCapabilityBase
{
    public override CapabilityDescriptor Describe() => new()
    {
        Id = CapabilityIds.ResourceSearch,
        Name = "Search External AI Resources",
        Description =
            "Searches an external AI resource provider (for example a model hub or dataset repository contributed by a specialist sub-plugin) with a normalized contract: " +
            "query, resource type, filters, sorting, page size, opaque cursor and provider-specific continuation. Never truncates available results: the response always includes " +
            "pagination.hasMore, pagination.nextCursor and pagination.providerContinuation for requesting the next page. The root container implements no vendor integration itself.",
        Tags = ["ai", "resource", "search", "dataset", "model", "external", "pagination", "discover"],
        Categories = ["ai.development", "ai.development.fundamentals"],
        Inputs = ["resource-search"],
        Outputs = ["resource-search-results"],
        Skills = ["ai-dataset-quality", "ai-artifacts-and-deployment"],
        InputSchema = Schema("""
        {
          "type": "object",
          "properties": {
            "provider": { "type": "string", "description": "External API provider id. Optional when exactly one provider is registered." },
            "query": { "type": "string", "default": "", "description": "Search query. May be empty to browse." },
            "resourceType": { "type": "string", "description": "Resource type filter such as dataset, model, paper, space or benchmark." },
            "filters": { "type": "object", "additionalProperties": { "type": "string" }, "description": "Provider-specific filter criteria." },
            "sortBy": { "type": "string" },
            "sortDirection": { "type": "string", "enum": ["asc", "desc"], "default": "asc" },
            "pageSize": { "type": "integer", "default": 20, "minimum": 1, "maximum": 200 },
            "cursor": { "type": "string", "description": "Opaque cursor from the previous page's pagination.nextCursor." },
            "continuation": { "type": "object", "additionalProperties": { "type": "string" }, "description": "Provider-specific continuation values from the previous page's pagination.providerContinuation." }
          }
        }
        """),
        Permissions = []
    };

    protected override async Task<CapabilityResult> ExecuteCoreAsync(MlIntelligenceRuntime runtime, CapabilityInvocation invocation, CancellationToken cancellationToken)
    {
        var provider = ResolveProvider(runtime, OptionalString(invocation, "provider"));
        var resourceType = OptionalString(invocation, "resourceType");
        if (resourceType is not null &&
            !provider.ResourceTypes.Contains("*", StringComparer.Ordinal) &&
            !provider.ResourceTypes.Contains(resourceType, StringComparer.OrdinalIgnoreCase))
        {
            throw new AiCapabilityException(
                AiErrorCodes.InvalidArguments,
                $"Provider '{provider.Id}' does not support resourceType '{resourceType}'. Supported types: {string.Join(", ", provider.ResourceTypes)}.");
        }

        var sortDirection = RequireOneOf(OptionalString(invocation, "sortDirection") ?? AiSortDirections.Ascending,
            [AiSortDirections.Ascending, AiSortDirections.Descending], "sortDirection");
        var pageSize = OptionalInt(invocation, "pageSize") ?? 20;
        if (pageSize is < 1 or > 200)
        {
            throw new AiCapabilityException(AiErrorCodes.InvalidArguments, "Argument 'pageSize' must be between 1 and 200.");
        }

        var request = new AiSearchRequest
        {
            Query = OptionalString(invocation, "query") ?? "",
            ResourceType = resourceType,
            Filters = OptionalStringMap(invocation, "filters"),
            SortBy = OptionalString(invocation, "sortBy"),
            SortDirection = sortDirection,
            PageSize = pageSize,
            Cursor = OptionalString(invocation, "cursor"),
            ProviderContinuation = OptionalStringMap(invocation, "continuation")
        };

        AiSearchResponse? response;
        try
        {
            response = await provider.SearchAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (AiProviderException ex)
        {
            throw new AiCapabilityException(ex.ErrorCode, $"External API provider '{provider.Id}' failed to search: {ex.Message}");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            throw new AiCapabilityException(AiErrorCodes.ProviderFailed, $"External API provider '{provider.Id}' failed to search: {ex.Message}");
        }

        if (response is null)
        {
            throw new AiCapabilityException(AiErrorCodes.ProviderFailed, $"External API provider '{provider.Id}' returned no search response.");
        }

        var rawPagination = response.Pagination ?? new AiPaginationInfo();
        var nextCursor = string.IsNullOrWhiteSpace(rawPagination.NextCursor) ? null : rawPagination.NextCursor;
        var providerContinuation = rawPagination.ProviderContinuation ?? new Dictionary<string, string>();
        var pagination = new AiPaginationInfo
        {
            HasMore = rawPagination.HasMore || nextCursor is not null,
            NextCursor = nextCursor,
            PageSize = rawPagination.PageSize ?? pageSize,
            TotalCount = rawPagination.TotalCount,
            ProviderContinuation = providerContinuation
        };

        var warnings = response.Warnings.ToList();
        if (pagination.HasMore && nextCursor is null && providerContinuation.Count == 0)
        {
            warnings.Add($"Provider '{provider.Id}' reported more results but returned neither nextCursor nor providerContinuation; the next page cannot be requested.");
        }

        return CapabilityResult.Ok(new
        {
            provider = provider.Id,
            providerName = provider.Name,
            query = request.Query,
            resourceType,
            filters = request.Filters,
            results = response.Results ?? [],
            count = response.Results?.Count ?? 0,
            pagination,
            metadata = response.Metadata,
            warnings,
            guidance = pagination.HasMore
                ? new[] { "More results are available. Request the next page with the same query and filters plus cursor=pagination.nextCursor and continuation=pagination.providerContinuation (when non-empty)." }
                : new[] { "No further pages are indicated by the provider." }
        }, warnings);
    }

    internal static IAiExternalApiProvider ResolveProvider(MlIntelligenceRuntime runtime, string? providerId)
    {
        var providers = runtime.Extensions.GetAll<IAiExternalApiProvider>();
        if (providerId is not null)
        {
            var match = providers.FirstOrDefault(item => string.Equals(item.Id, providerId, StringComparison.OrdinalIgnoreCase));
            if (match is null)
            {
                throw new AiCapabilityException(
                    AiErrorCodes.ProviderNotFound,
                    $"External API provider '{providerId}' is not registered. Registered providers: {(providers.Count == 0 ? "none" : string.Join(", ", providers.Select(item => item.Id)))}. " +
                    "Install a specialist integration plugin to add one.");
            }

            return match;
        }

        if (providers.Count == 1)
        {
            return providers[0];
        }

        if (providers.Count == 0)
        {
            throw new AiCapabilityException(
                AiErrorCodes.ProviderNotFound,
                "No external API providers are registered. The root AI container defines search contracts but implements no vendor integrations; install a specialist integration plugin that contributes an IAiExternalApiProvider.");
        }

        throw new AiCapabilityException(
            AiErrorCodes.ProviderAmbiguous,
            $"Multiple external API providers are registered: {string.Join(", ", providers.Select(item => item.Id))}. Specify 'provider' explicitly.");
    }
}

internal sealed class ResourceInspectCapability : AiCapabilityBase
{
    public override CapabilityDescriptor Describe() => new()
    {
        Id = CapabilityIds.ResourceInspect,
        Name = "Inspect External AI Resource",
        Description = "Retrieves detailed metadata for one external resource (dataset, model, paper, ...) from a registered external API provider before selecting it for a project.",
        Tags = ["ai", "resource", "inspect", "dataset", "model", "external", "discover"],
        Categories = ["ai.development", "ai.development.fundamentals"],
        Inputs = ["resource-lookup"],
        Outputs = ["resource-details"],
        Skills = ["ai-dataset-quality"],
        InputSchema = Schema("""
        {
          "type": "object",
          "required": ["externalId"],
          "properties": {
            "provider": { "type": "string", "description": "External API provider id. Optional when exactly one provider is registered." },
            "externalId": { "type": "string", "description": "Provider-specific resource identifier." },
            "resourceType": { "type": "string" },
            "version": { "type": "string" }
          }
        }
        """),
        Permissions = []
    };

    protected override async Task<CapabilityResult> ExecuteCoreAsync(MlIntelligenceRuntime runtime, CapabilityInvocation invocation, CancellationToken cancellationToken)
    {
        var provider = ResourceSearchCapability.ResolveProvider(runtime, OptionalString(invocation, "provider"));
        var externalId = RequireString(invocation, "externalId");
        var request = new AiResourceLookupRequest
        {
            ProviderId = provider.Id,
            ExternalId = externalId,
            ResourceType = OptionalString(invocation, "resourceType"),
            Version = OptionalString(invocation, "version")
        };

        AiResourceDetails? details;
        try
        {
            details = await provider.GetResourceAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (AiProviderException ex)
        {
            throw new AiCapabilityException(ex.ErrorCode, $"External API provider '{provider.Id}' failed to inspect '{externalId}': {ex.Message}");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            throw new AiCapabilityException(AiErrorCodes.ProviderFailed, $"External API provider '{provider.Id}' failed to inspect '{externalId}': {ex.Message}");
        }

        if (details is null)
        {
            throw new AiCapabilityException(
                AiErrorCodes.ResourceNotFound,
                $"External API provider '{provider.Id}' did not find resource '{externalId}'. Search with ai.resource.search to confirm the identifier.");
        }

        return CapabilityResult.Ok(new
        {
            provider = provider.Id,
            resource = details.Resource,
            details = new
            {
                description = details.Description ?? details.Resource.Description,
                tags = details.Tags,
                metadata = details.Metadata
            },
            guidance = new[]
            {
                "Explain to the user what the resource is, its license/access requirements and why it is or is not suitable before selecting it.",
                "Register a chosen dataset with ai.dataset.add so its provenance is captured."
            }
        });
    }
}
