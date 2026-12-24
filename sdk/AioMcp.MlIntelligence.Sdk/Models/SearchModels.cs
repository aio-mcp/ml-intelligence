namespace AioMcp.MlIntelligence.Sdk.Models;

/// <summary>Sort direction values for external resource searches.</summary>
public static class AiSortDirections
{
    /// <summary>Ascending order.</summary>
    public const string Ascending = "asc";

    /// <summary>Descending order.</summary>
    public const string Descending = "desc";
}

/// <summary>
/// A provider-neutral search request for external AI resources.
/// </summary>
/// <remarks>
/// <see cref="Cursor"/> is an opaque continuation token produced by the provider. When a provider
/// needs additional continuation data, it is carried unchanged in
/// <see cref="AiPaginationInfo.ProviderContinuation"/> and supplied back here on the next request.
/// The contract makes no assumption about how a provider implements pagination.
/// </remarks>
public sealed record AiSearchRequest
{
    /// <summary>Gets the search query. May be empty to browse or list resources.</summary>
    public string Query { get; init; } = "";

    /// <summary>Gets an optional resource type filter; see <see cref="AiResourceTypes"/>.</summary>
    public string? ResourceType { get; init; }

    /// <summary>Gets provider-specific filter criteria as string key/value pairs.</summary>
    public IReadOnlyDictionary<string, string> Filters { get; init; } = new Dictionary<string, string>();

    /// <summary>Gets the provider-specific field to sort by, when supported.</summary>
    public string? SortBy { get; init; }

    /// <summary>Gets the sort direction; one of <see cref="AiSortDirections"/>.</summary>
    public string SortDirection { get; init; } = AiSortDirections.Ascending;

    /// <summary>Gets the requested maximum number of results in one page.</summary>
    public int PageSize { get; init; } = 20;

    /// <summary>Gets the opaque continuation cursor returned by the previous page, if any.</summary>
    public string? Cursor { get; init; }

    /// <summary>Gets provider-specific continuation data returned by the previous page, if any.</summary>
    public IReadOnlyDictionary<string, string> ProviderContinuation { get; init; } = new Dictionary<string, string>();
}

/// <summary>A normalized pagination contract for search results.</summary>
public sealed record AiPaginationInfo
{
    /// <summary>Gets a value indicating whether more results are available.</summary>
    public bool HasMore { get; init; }

    /// <summary>Gets the opaque cursor to pass as <see cref="AiSearchRequest.Cursor"/> when requesting the next page.</summary>
    public string? NextCursor { get; init; }

    /// <summary>Gets the page size applied by the provider, when different from the requested size.</summary>
    public int? PageSize { get; init; }

    /// <summary>Gets the total number of matching results, when the provider reports it.</summary>
    public int? TotalCount { get; init; }

    /// <summary>Gets provider-specific continuation values that must be echoed on the next request.</summary>
    public IReadOnlyDictionary<string, string> ProviderContinuation { get; init; } = new Dictionary<string, string>();
}

/// <summary>One search hit: a resource reference with optional ranking information.</summary>
public sealed record AiSearchResult
{
    /// <summary>Gets the common resource reference.</summary>
    public required AiResourceReference Resource { get; init; }

    /// <summary>Gets the provider relevance score, when available.</summary>
    public double? Score { get; init; }

    /// <summary>Gets additional result-specific metadata.</summary>
    public IReadOnlyDictionary<string, JsonElement> Metadata { get; init; } = new Dictionary<string, JsonElement>();
}

/// <summary>The normalized response from an external resource search.</summary>
public sealed record AiSearchResponse
{
    /// <summary>Gets the identifier of the provider that produced the response.</summary>
    public required string ProviderId { get; init; }

    /// <summary>Gets the result items for the current page.</summary>
    public IReadOnlyList<AiSearchResult> Results { get; init; } = [];

    /// <summary>Gets normalized pagination information.</summary>
    public AiPaginationInfo Pagination { get; init; } = new();

    /// <summary>Gets provider-specific search metadata such as applied filters or query interpretation.</summary>
    public IReadOnlyDictionary<string, JsonElement> Metadata { get; init; } = new Dictionary<string, JsonElement>();

    /// <summary>Gets non-fatal warnings produced while handling the search.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];
}

/// <summary>A request to inspect one external resource in detail.</summary>
public sealed record AiResourceLookupRequest
{
    /// <summary>Gets the identifier of the provider that owns the resource.</summary>
    public required string ProviderId { get; init; }

    /// <summary>Gets the provider's identifier for the resource.</summary>
    public required string ExternalId { get; init; }

    /// <summary>Gets the optional resource type hint.</summary>
    public string? ResourceType { get; init; }

    /// <summary>Gets the optional version, revision or tag to inspect.</summary>
    public string? Version { get; init; }
}

/// <summary>Detailed metadata for one external resource.</summary>
public sealed record AiResourceDetails
{
    /// <summary>Gets the common resource reference.</summary>
    public required AiResourceReference Resource { get; init; }

    /// <summary>Gets a detailed description, when available.</summary>
    public string? Description { get; init; }

    /// <summary>Gets tags or task categories associated with the resource.</summary>
    public IReadOnlyList<string> Tags { get; init; } = [];

    /// <summary>Gets additional provider-specific metadata.</summary>
    public IReadOnlyDictionary<string, JsonElement> Metadata { get; init; } = new Dictionary<string, JsonElement>();
}

/// <summary>
/// Error raised by an external resource or specialist provider with a stable error code.
/// </summary>
public sealed class AiProviderException : Exception
{
    /// <summary>Initializes a new provider exception.</summary>
    /// <param name="message">Human-readable explanation of the failure.</param>
    /// <param name="errorCode">Stable machine-readable error code.</param>
    /// <param name="providerId">Identifier of the provider that failed, when known.</param>
    /// <param name="retryable">Whether retrying may succeed.</param>
    /// <param name="details">Optional structured details.</param>
    /// <param name="innerException">Optional inner exception.</param>
    public AiProviderException(
        string message,
        string errorCode = AiErrorCodes.ProviderFailed,
        string? providerId = null,
        bool retryable = false,
        JsonElement? details = null,
        Exception? innerException = null)
        : base(message, innerException)
    {
        ErrorCode = string.IsNullOrWhiteSpace(errorCode) ? AiErrorCodes.ProviderFailed : errorCode;
        ProviderId = providerId;
        Retryable = retryable;
        Details = details;
    }

    /// <summary>Gets the stable machine-readable error code.</summary>
    public string ErrorCode { get; }

    /// <summary>Gets the identifier of the provider that failed, when known.</summary>
    public string? ProviderId { get; }

    /// <summary>Gets a value indicating whether retrying the operation may succeed.</summary>
    public bool Retryable { get; }

    /// <summary>Gets optional structured error details.</summary>
    public JsonElement? Details { get; }
}
