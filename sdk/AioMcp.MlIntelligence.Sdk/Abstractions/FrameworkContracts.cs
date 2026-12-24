namespace AioMcp.MlIntelligence.Sdk.Abstractions;

/// <summary>
/// Describes an AI framework or runtime that vendors and specialist plugins can register with the
/// container, such as PyTorch, TensorFlow, ONNX Runtime, a classical ML library or a proprietary
/// inference engine.
/// </summary>
/// <remarks>
/// <para>
/// The root SDK does not depend on or hardcode any framework. Framework vendors and integrations
/// register an implementation during plugin configuration or initialisation, and the root container
/// exposes registered frameworks through <c>ai.framework.list</c> so the model can ask the user which
/// framework to use and record the choice on the project and experiments.
/// </para>
/// <para>
/// A framework registration is descriptive metadata plus a routing contract: it tells the model
/// which disciplines, accelerator backends, language bindings, skills and capabilities belong to the
/// framework. Executable framework behaviour (training, export, inference) is contributed by the
/// specialist plugin through capabilities and <see cref="IAiTrainingJobExecutor"/> implementations.
/// </para>
/// </remarks>
public interface IAiFramework : IAiExtension
{
    /// <summary>Gets discipline identifiers this framework supports; use <c>*</c> for all disciplines.</summary>
    IReadOnlyList<string> Disciplines { get; }

    /// <summary>Gets categories describing the framework, such as <c>deep-learning</c>, <c>training</c> or <c>inference</c>.</summary>
    IReadOnlyList<string> Categories { get; }

    /// <summary>Gets language bindings or SDKs the framework offers, such as <c>python</c>, <c>csharp</c> or <c>cpp</c>.</summary>
    IReadOnlyList<string> LanguageBindings { get; }

    /// <summary>Gets accelerator backends the framework integration can target, such as <c>cpu</c>, <c>cuda</c>, <c>rocm</c> or <c>metal</c>.</summary>
    IReadOnlyList<string> SupportedAcceleratorBackends { get; }

    /// <summary>Gets a value indicating whether the integration supports training or fine-tuning.</summary>
    bool SupportsTraining { get; }

    /// <summary>Gets a value indicating whether the integration supports inference or export for serving.</summary>
    bool SupportsInference { get; }

    /// <summary>Gets specialist skill identifiers to load when working with this framework.</summary>
    IReadOnlyList<string> Skills { get; }

    /// <summary>Gets specialist capability identifiers provided for this framework.</summary>
    IReadOnlyList<string> Capabilities { get; }
}
