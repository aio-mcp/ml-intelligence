using System.Runtime.CompilerServices;
using AioMcp.MlIntelligence.Sdk.Abstractions;
using AioMcp.MlIntelligence.Sdk.Extensibility;
using AioMcp.MlIntelligence.Sdk.Models;

namespace AioMcp.Plugins.MlIntelligence.Runtime;

/// <summary>
/// Per-plugin runtime services. One instance is created in <c>InitializeAsync</c> and attached to
/// the plugin's <see cref="IPluginContext"/> so stateless capabilities can resolve it.
/// </summary>
internal sealed class MlIntelligenceRuntime : IAsyncDisposable
{
    private static readonly ConditionalWeakTable<IPluginContext, MlIntelligenceRuntime> Attached = new();

    public MlIntelligenceRuntime(IPluginContext context, IAiExtensionRegistry extensions)
    {
        Context = context;
        Extensions = extensions;
        Events = new AiEventPublisher(context, extensions);
        Projects = new ProjectStore(context);
        Datasets = new DatasetStore();
        Experiments = new ExperimentStore();
        Artifacts = new ArtifactStore(extensions, Events);
        Jobs = new TrainingJobManager(extensions, Events, Experiments, Artifacts, context.Logger);
        LocalHardware = new LocalHardwareResourceProvider();
        Hardware = new HardwareService(extensions, context.Logger);
        Foundations = new FoundationsDiscipline();
        BuiltInTemplates = [new FoundationsProjectTemplate()];
    }

    public IPluginContext Context { get; }

    public IPluginLogger Logger => Context.Logger;

    public IAiExtensionRegistry Extensions { get; }

    public AiEventPublisher Events { get; }

    public ProjectStore Projects { get; }

    public DatasetStore Datasets { get; }

    public ExperimentStore Experiments { get; }

    public ArtifactStore Artifacts { get; }

    public TrainingJobManager Jobs { get; }

    public LocalHardwareResourceProvider LocalHardware { get; }

    public HardwareService Hardware { get; }

    public FoundationsDiscipline Foundations { get; }

    public IReadOnlyList<IAiProjectTemplate> BuiltInTemplates { get; }

    public static MlIntelligenceRuntime Attach(IPluginContext context, MlIntelligenceRuntime runtime)
    {
        lock (Attached)
        {
            Attached.Remove(context);
            Attached.Add(context, runtime);
        }

        return runtime;
    }

    public static void Detach(IPluginContext context, MlIntelligenceRuntime runtime)
    {
        lock (Attached)
        {
            if (Attached.TryGetValue(context, out var current) && ReferenceEquals(current, runtime))
            {
                Attached.Remove(context);
            }
        }
    }

    /// <summary>Resolves the runtime attached to a plugin context, or throws a structured error.</summary>
    public static MlIntelligenceRuntime For(IPluginContext context)
    {
        if (Attached.TryGetValue(context, out var runtime))
        {
            return runtime;
        }

        throw new AiCapabilityException(
            AiErrorCodes.RuntimeNotInitialised,
            "The AI container runtime has not been initialised for this plugin context. Ensure the aio.ml-intelligence plugin is installed and activated.");
    }

    /// <summary>Returns the built-in discipline followed by registered specialist disciplines, de-duplicated by id.</summary>
    public IReadOnlyList<IAiDiscipline> GetDisciplines()
    {
        var list = new List<IAiDiscipline> { Foundations };
        foreach (var discipline in Extensions.GetAll<IAiDiscipline>())
        {
            if (!list.Any(existing => string.Equals(existing.Id, discipline.Id, StringComparison.OrdinalIgnoreCase)))
            {
                list.Add(discipline);
            }
        }

        return list;
    }

    /// <summary>Returns built-in templates followed by registered templates, de-duplicated by id (built-ins win).</summary>
    public IReadOnlyList<IAiProjectTemplate> GetTemplates()
    {
        var list = BuiltInTemplates.ToList();
        foreach (var template in Extensions.GetAll<IAiProjectTemplate>())
        {
            if (!list.Any(existing => string.Equals(existing.Id, template.Id, StringComparison.OrdinalIgnoreCase)))
            {
                list.Add(template);
            }
        }

        return list;
    }

    /// <summary>Determines whether a provider's discipline list applies to a project discipline.</summary>
    public static bool MatchesDiscipline(IReadOnlyList<string> supported, string? disciplineId)
    {
        if (supported.Count == 0 || supported.Any(item => item == "*"))
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(disciplineId))
        {
            return false;
        }

        return supported.Any(item => string.Equals(item, disciplineId, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Returns AI frameworks registered by vendor or specialist plugins that support the given
    /// discipline. All registered frameworks are returned when <paramref name="disciplineId"/> is null.
    /// </summary>
    public IReadOnlyList<IAiFramework> GetFrameworks(string? disciplineId = null)
    {
        var frameworks = Extensions.GetAll<IAiFramework>();
        if (string.IsNullOrWhiteSpace(disciplineId))
        {
            return frameworks;
        }

        return frameworks.Where(framework => MatchesDiscipline(framework.Disciplines, disciplineId)).ToList();
    }

    /// <summary>Resolves a registered framework and verifies that it supports the discipline.</summary>
    public IAiFramework ResolveFramework(string frameworkId, string? disciplineId)
    {
        var framework = Extensions.Find<IAiFramework>(frameworkId);
        if (framework is null)
        {
            var registered = Extensions.GetAll<IAiFramework>();
            throw new AiCapabilityException(
                AiErrorCodes.FrameworkNotFound,
                $"AI framework '{frameworkId}' is not registered. Registered frameworks: {(registered.Count == 0 ? "none" : string.Join(", ", registered.Select(item => item.Id)))}. " +
                "Use ai.framework.list to inspect available frameworks; install a framework integration plugin to add one, or continue with a framework-agnostic project.");
        }

        if (!string.IsNullOrWhiteSpace(disciplineId) && !MatchesDiscipline(framework.Disciplines, disciplineId))
        {
            var compatible = GetFrameworks(disciplineId);
            throw new AiCapabilityException(
                AiErrorCodes.FrameworkNotCompatible,
                $"AI framework '{framework.Id}' does not support discipline '{disciplineId}'. Compatible frameworks: {(compatible.Count == 0 ? "none" : string.Join(", ", compatible.Select(item => item.Id)))}. " +
                $"Use ai.framework.list disciplineId='{disciplineId}' to inspect options.");
        }

        return framework;
    }

    /// <summary>Picks a training executor by explicit id or by the only executor supporting a discipline.</summary>
    public (IAiTrainingJobExecutor? Executor, string? ErrorCode, string? Error) ResolveExecutor(string? executorId, string? disciplineId)
    {
        var executors = Extensions.GetAll<IAiTrainingJobExecutor>();
        if (!string.IsNullOrWhiteSpace(executorId))
        {
            var found = executors.FirstOrDefault(item => string.Equals(item.Id, executorId.Trim(), StringComparison.OrdinalIgnoreCase));
            return found is not null
                ? (found, null, null)
                : (null, AiErrorCodes.ExecutorNotFound,
                    $"Training executor '{executorId}' is not registered. Registered executors: {(executors.Count == 0 ? "none" : string.Join(", ", executors.Select(item => item.Id)))}.");
        }

        var candidates = executors.Where(item => MatchesDiscipline(item.Disciplines, disciplineId)).ToList();
        if (candidates.Count == 1)
        {
            return (candidates[0], null, null);
        }

        if (candidates.Count == 0)
        {
            var suffix = string.IsNullOrWhiteSpace(disciplineId) ? "" : $" for discipline '{disciplineId}'";
            return (null, AiErrorCodes.ExecutorNotFound,
                $"No training executor is registered{suffix}. Registered executors: {(executors.Count == 0 ? "none" : string.Join(", ", executors.Select(item => item.Id)))}. " +
                "Install and activate a specialist training sub-plugin before submitting training jobs.");
        }

        return (null, AiErrorCodes.InvalidArguments,
            $"Multiple training executors match{suffixText(disciplineId)}: {string.Join(", ", candidates.Select(item => item.Id))}. Specify 'executorId' explicitly.");

        static string suffixText(string? value) => string.IsNullOrWhiteSpace(value) ? "" : $" discipline '{value}'";
    }

    public ValueTask DisposeAsync() => Jobs.DisposeAsync();
}
