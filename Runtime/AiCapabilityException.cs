using AioMcp.MlIntelligence.Sdk.Models;

namespace AioMcp.Plugins.MlIntelligence.Runtime;

/// <summary>Domain error translated by the capability base class into a failed capability result.</summary>
internal sealed class AiCapabilityException : Exception
{
    public AiCapabilityException(string errorCode, string message, IReadOnlyList<string>? warnings = null)
        : base(message)
    {
        ErrorCode = string.IsNullOrWhiteSpace(errorCode) ? AiErrorCodes.ExecutionFailed : errorCode;
        Warnings = warnings ?? [];
    }

    public string ErrorCode { get; }

    public IReadOnlyList<string> Warnings { get; }
}
