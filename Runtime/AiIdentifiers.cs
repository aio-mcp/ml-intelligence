using System.Text.RegularExpressions;
using AioMcp.MlIntelligence.Sdk.Models;

namespace AioMcp.Plugins.MlIntelligence.Runtime;

/// <summary>Validation helpers for identifiers and ids used as file names.</summary>
internal static partial class AiIdentifiers
{
    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._-]{0,127}$", RegexOptions.CultureInvariant)]
    private static partial Regex SafeIdPattern();

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{0,63}$", RegexOptions.CultureInvariant)]
    private static partial Regex StageIdPattern();

    /// <summary>Generates a new identifier with the supplied prefix.</summary>
    public static string NewId(string prefix) => prefix + Guid.NewGuid().ToString("N")[..16];

    /// <summary>Determines whether an identifier is safe to use as a file name.</summary>
    public static bool IsSafeId(string? value) =>
        !string.IsNullOrWhiteSpace(value) && SafeIdPattern().IsMatch(value);

    /// <summary>Throws a structured argument error when an identifier is missing or unsafe.</summary>
    public static string RequireSafeId(string? value, string name)
    {
        if (!IsSafeId(value))
        {
            throw new AiCapabilityException(
                AiErrorCodes.InvalidArguments,
                $"Argument '{name}' must be 1-128 characters of letters, digits, '.', '_' or '-' and start with a letter or digit.");
        }

        return value!;
    }

    /// <summary>Validates a lifecycle stage identifier.</summary>
    public static bool IsValidStageId(string? value) =>
        !string.IsNullOrWhiteSpace(value) && StageIdPattern().IsMatch(value);
}
