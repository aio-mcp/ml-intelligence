namespace AioMcp.MlIntelligence.Sdk;

/// <summary>
/// Version and identity information for the shared AI container SDK.
/// </summary>
/// <remarks>
/// <para>
/// The SDK has no dependency on any machine-learning framework. Frameworks belong to specialist
/// sub-plugins that reference this package and contribute implementations through the contracts in
/// <see cref="Abstractions"/> and <see cref="Extensibility"/>.
/// </para>
/// <para>
/// The assembly name ends with <c>.Sdk</c> on purpose: the AIO MCP host unifies contract assemblies
/// with that suffix in the default load context so event and contract types keep one identity across
/// plugin boundaries. Reference this package from sub-plugins; do not copy the types.
/// </para>
/// </remarks>
public static class AiContainerSdkInfo
{
    /// <summary>Gets the semantic version of the SDK contract package.</summary>
    public const string Version = "1.0.0";

    /// <summary>Gets the identifier of the root AI container plugin that owns these contracts.</summary>
    public const string RootPluginId = "aio.ml-intelligence";

    /// <summary>Gets the prefix used by every capability contributed by the root container.</summary>
    public const string CapabilityPrefix = "ai.";

    /// <summary>Gets the prefix used by every domain event type defined by this SDK.</summary>
    public const string EventTypePrefix = "ai.";
}
