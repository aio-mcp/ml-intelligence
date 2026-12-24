using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using AIO.Sdk.Capabilities;
using AioMcp.MlIntelligence.Sdk.Models;
using AioMcp.Plugins.MlIntelligence.Runtime;

namespace AioMcp.Plugins.MlIntelligence.Capabilities;

/// <summary>
/// Base class for root container capabilities: resolves the runtime, converts domain and JSON
/// errors into structured failed results, and emits <c>ai.capability.executed</c> on the core bus.
/// </summary>
internal abstract class AiCapabilityBase : ICapability
{
    public abstract CapabilityDescriptor Describe();

    public async Task<CapabilityResult> ExecuteAsync(CapabilityInvocation invocation, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        var descriptor = Describe();

        MlIntelligenceRuntime runtime;
        try
        {
            runtime = MlIntelligenceRuntime.For(invocation.Services);
        }
        catch (AiCapabilityException ex)
        {
            return CapabilityResult.Fail(ex.Message, ex.ErrorCode);
        }

        CapabilityResult result;
        try
        {
            result = await ExecuteCoreAsync(runtime, invocation, cancellationToken).ConfigureAwait(false);
        }
        catch (AiCapabilityException ex)
        {
            result = CapabilityResult.Fail(ex.Message, ex.ErrorCode);
            if (ex.Warnings.Count > 0)
            {
                result = result with { Warnings = ex.Warnings };
            }
        }
        catch (JsonException ex)
        {
            result = CapabilityResult.Fail($"Invalid arguments for '{descriptor.Id}': {ex.Message}", AiErrorCodes.InvalidArguments);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            var cancelledMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            await runtime.Events.PublishCapabilityExecutedAsync(descriptor.Id, false, cancelledMs, "cancelled", "The operation was cancelled.", CancellationToken.None).ConfigureAwait(false);
            throw;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            runtime.Logger.Error($"Capability '{descriptor.Id}' failed unexpectedly: {ex.Message}", ex);
            result = CapabilityResult.Fail($"Unexpected error in '{descriptor.Id}': {ex.Message}", AiErrorCodes.InternalError);
        }

        var durationMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        await runtime.Events.PublishCapabilityExecutedAsync(descriptor.Id, result.Success, durationMs, result.ErrorCode, result.Error, CancellationToken.None).ConfigureAwait(false);
        return result;
    }

    protected abstract Task<CapabilityResult> ExecuteCoreAsync(
        MlIntelligenceRuntime runtime,
        CapabilityInvocation invocation,
        CancellationToken cancellationToken);

    protected static JsonNode Schema(string json) =>
        JsonNode.Parse(json, documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true })
        ?? throw new InvalidOperationException("Input schema JSON must not be null.");

    protected static string RequireString(CapabilityInvocation invocation, string name)
    {
        var value = invocation.GetStringArgument(name);
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new AiCapabilityException(
                AiErrorCodes.InvalidArguments,
                $"Argument '{name}' is required and must be a non-empty string.");
        }

        return value.Trim();
    }

    protected static string? OptionalString(CapabilityInvocation invocation, string name)
    {
        if (!invocation.TryGetArgument(name, out var value) || value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            return null;
        }

        if (value.ValueKind != JsonValueKind.String)
        {
            throw new AiCapabilityException(AiErrorCodes.InvalidArguments, $"Argument '{name}' must be a string.");
        }

        var text = value.GetString();
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    protected static bool? OptionalBool(CapabilityInvocation invocation, string name)
    {
        if (!invocation.TryGetArgument(name, out var value) || value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            return null;
        }

        if (value.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            return value.GetBoolean();
        }

        if (value.ValueKind == JsonValueKind.String && bool.TryParse(value.GetString(), out var parsed))
        {
            return parsed;
        }

        throw new AiCapabilityException(AiErrorCodes.InvalidArguments, $"Argument '{name}' must be a boolean.");
    }

    protected static int? OptionalInt(CapabilityInvocation invocation, string name)
    {
        if (!invocation.TryGetArgument(name, out var value) || value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            return null;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number))
        {
            return number;
        }

        if (value.ValueKind == JsonValueKind.String && int.TryParse(value.GetString(), out var parsed))
        {
            return parsed;
        }

        throw new AiCapabilityException(AiErrorCodes.InvalidArguments, $"Argument '{name}' must be an integer.");
    }

    protected static Dictionary<string, string> OptionalStringMap(CapabilityInvocation invocation, string name)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!invocation.TryGetArgument(name, out var value) || value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            return result;
        }

        if (value.ValueKind != JsonValueKind.Object)
        {
            throw new AiCapabilityException(AiErrorCodes.InvalidArguments, $"Argument '{name}' must be a JSON object with string values.");
        }

        foreach (var property in value.EnumerateObject())
        {
            if (property.Value.ValueKind == JsonValueKind.String)
            {
                result[property.Name] = property.Value.GetString() ?? "";
            }
            else if (property.Value.ValueKind is JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False)
            {
                result[property.Name] = property.Value.GetRawText();
            }
            else
            {
                throw new AiCapabilityException(AiErrorCodes.InvalidArguments, $"Argument '{name}.{property.Name}' must be a string or scalar value.");
            }
        }

        return result;
    }

    protected static Dictionary<string, JsonElement> OptionalObjectMap(CapabilityInvocation invocation, string name)
    {
        var result = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        if (!invocation.TryGetArgument(name, out var value) || value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            return result;
        }

        if (value.ValueKind != JsonValueKind.Object)
        {
            throw new AiCapabilityException(AiErrorCodes.InvalidArguments, $"Argument '{name}' must be a JSON object.");
        }

        foreach (var property in value.EnumerateObject())
        {
            result[property.Name] = property.Value.Clone();
        }

        return result;
    }

    /// <summary>Reads an optional nested object argument as a typed record.</summary>
    protected static T? OptionalObject<T>(CapabilityInvocation invocation, string name)
        where T : class
    {
        if (!invocation.TryGetArgument(name, out var value) || value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            return null;
        }

        if (value.ValueKind != JsonValueKind.Object)
        {
            throw new AiCapabilityException(AiErrorCodes.InvalidArguments, $"Argument '{name}' must be a JSON object.");
        }

        try
        {
            return value.Deserialize<T>(AioJson.Options);
        }
        catch (JsonException ex)
        {
            throw new AiCapabilityException(AiErrorCodes.InvalidArguments, $"Argument '{name}' is invalid: {ex.Message}");
        }
    }

    protected static IReadOnlyList<string> OptionalStringList(CapabilityInvocation invocation, string name)
    {
        if (!invocation.TryGetArgument(name, out var value) || value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            return [];
        }

        if (value.ValueKind != JsonValueKind.Array)
        {
            throw new AiCapabilityException(AiErrorCodes.InvalidArguments, $"Argument '{name}' must be an array of strings.");
        }

        var list = new List<string>();
        foreach (var item in value.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String)
            {
                throw new AiCapabilityException(AiErrorCodes.InvalidArguments, $"Argument '{name}' must contain only strings.");
            }

            var text = item.GetString();
            if (!string.IsNullOrWhiteSpace(text))
            {
                list.Add(text.Trim());
            }
        }

        return list;
    }

    protected static IReadOnlyList<int> OptionalIntList(CapabilityInvocation invocation, string name)
    {
        if (!invocation.TryGetArgument(name, out var value) || value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            return [];
        }

        if (value.ValueKind != JsonValueKind.Array)
        {
            throw new AiCapabilityException(AiErrorCodes.InvalidArguments, $"Argument '{name}' must be an array of integers.");
        }

        var list = new List<int>();
        foreach (var item in value.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.Number && item.TryGetInt32(out var number))
            {
                list.Add(number);
            }
            else
            {
                throw new AiCapabilityException(AiErrorCodes.InvalidArguments, $"Argument '{name}' must contain only integers.");
            }
        }

        return list;
    }

    protected static string RequireOneOf(string value, IReadOnlyList<string> allowed, string name)
    {
        var match = allowed.FirstOrDefault(item => string.Equals(item, value, StringComparison.OrdinalIgnoreCase));
        if (match is null)
        {
            throw new AiCapabilityException(
                AiErrorCodes.InvalidArguments,
                $"Argument '{name}' must be one of: {string.Join(", ", allowed)}. Received '{value}'.");
        }

        return match;
    }
}
