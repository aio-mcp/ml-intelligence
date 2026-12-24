using AIO.Sdk.Categories;
using AioMcp.MlIntelligence.Sdk.Extensibility;
using AioMcp.Plugins.MlIntelligence.Capabilities;
using AioMcp.Plugins.MlIntelligence.Runtime;
using AioMcp.Plugins.MlIntelligence.Skills;

namespace AioMcp.Plugins.MlIntelligence;

/// <summary>
/// Entry point for the AI container (root AI plugin). It registers the general AI development
/// categories, capabilities and skills, and owns the runtime that manages AI projects, experiment
/// history, background training jobs, observability, hardware discovery, resource search and artifacts.
/// Specialist AI disciplines are contributed by separate sub-plugins built on the shared SDK.
/// </summary>
public sealed class MlIntelligencePlugin : IAioPlugin, IAioPluginLifecycle
{
    private readonly IAiExtensionRegistry _registry;
    private MlIntelligenceRuntime? _runtime;

    /// <summary>Initializes a plugin that uses the process-wide shared extension registry.</summary>
    public MlIntelligencePlugin() : this(AiContainerExtensions.Shared)
    {
    }

    /// <summary>Initializes a plugin with an explicit extension registry (used for isolated tests).</summary>
    internal MlIntelligencePlugin(IAiExtensionRegistry registry)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
    }

    /// <summary>Registers the root AI container categories, capabilities and general AI skills.</summary>
    /// <param name="builder">The host plugin builder.</param>
    public void Configure(IPluginBuilder builder)
    {
        var skills = AiSkillCatalog.DescribeAll();
        var skillIds = skills.Select(skill => skill.Id).ToList();

        builder
            .AddCategory(new TaskCategoryDescriptor
            {
                Id = "ai.development",
                Name = "AI Development (Container)",
                Description =
                    "Building AI systems from idea to delivery with the root AI container: structured AI project lifecycle, experiment design and history, " +
                    "background training job orchestration with telemetry, evaluation and benchmark contracts, hardware discovery and resource assessment, " +
                    "dataset provenance and external resource search with pagination, model artifact management, deployment and scaling guidance, and guided explanation. " +
                    "Specialist disciplines (LLM, vision, audio, ...) are delivered by separate sub-plugins built on the shared SDK.",
                Tags =
                [
                    "ai", "ml", "machine-learning", "deep-learning", "ai-container", "project", "lifecycle",
                    "experiment", "training", "background-jobs", "telemetry", "observability", "dataset",
                    "evaluation", "benchmark", "hardware", "gpu", "artifacts", "deployment", "scaling", "sdk"
                ],
                Capabilities = CapabilityIds.All,
                Skills = skillIds,
                Examples =
                [
                    "Let's build an AI system: help me define the objective and scaffold a project",
                    "Create an experiment for a small baseline model and explain the architecture",
                    "Start training in the background and explain the telemetry",
                    "Search external datasets and register the one we choose with provenance",
                    "Compare my experiments and explain which result is better",
                    "Check whether this model can be trained on my hardware and what my options are"
                ]
            })
            .AddCategory(new TaskCategoryDescriptor
            {
                Id = "ai.development.fundamentals",
                Name = "AI Development Fundamentals and Guidance",
                Description =
                    "General AI engineering knowledge and guidance owned by the root container: what machine learning is, datasets and quality, experiment design and reproducibility, " +
                    "training and evaluation fundamentals, hardware realities, artifacts and deployment guidance, and how to explain decisions to users. " +
                    "No specialist discipline implementations live here; use ai.discipline.list to find specialist skills contributed by sub-plugins.",
                Parent = "ai.development",
                Tags = ["ai", "ml", "fundamentals", "knowledge", "guidance", "skills", "reproducibility", "hardware", "evaluation"],
                Capabilities = CapabilityIds.All,
                Skills = skillIds,
                Examples =
                [
                    "Explain what train/validation/test splits are and why they matter",
                    "Teach me what training changes in a model",
                    "How should I design experiments and avoid overfitting?",
                    "What hardware do I need and when should I move to remote infrastructure?"
                ]
            })
            .AddCapability<ProjectCreateCapability>()
            .AddCapability<ProjectGetCapability>()
            .AddCapability<ProjectUpdateCapability>()
            .AddCapability<ProjectListCapability>()
            .AddCapability<DisciplineListCapability>()
            .AddCapability<FrameworkListCapability>()
            .AddCapability<ExtensionListCapability>()
            .AddCapability<DatasetAddCapability>()
            .AddCapability<DatasetStatusSetCapability>()
            .AddCapability<DatasetListCapability>()
            .AddCapability<ArtifactRegisterCapability>()
            .AddCapability<ArtifactListCapability>()
            .AddCapability<ExperimentCreateCapability>()
            .AddCapability<ExperimentGetCapability>()
            .AddCapability<ExperimentListCapability>()
            .AddCapability<ExperimentCompareCapability>()
            .AddCapability<TrainingSubmitCapability>()
            .AddCapability<TrainingStatusCapability>()
            .AddCapability<TrainingTelemetryCapability>()
            .AddCapability<TrainingControlCapability>()
            .AddCapability<TrainingListCapability>()
            .AddCapability<EvaluationRunCapability>()
            .AddCapability<BenchmarkRunCapability>()
            .AddCapability<HardwareDiscoverCapability>()
            .AddCapability<DeploymentGuidanceCapability>()
            .AddCapability<ResourceSearchCapability>()
            .AddCapability<ResourceInspectCapability>();

        foreach (var skill in skills)
        {
            builder.AddSkill(skill);
        }
    }

    /// <inheritdoc />
    public Task InitializeAsync(IPluginContext context, CancellationToken cancellationToken)
    {
        _runtime = MlIntelligenceRuntime.Attach(context, new MlIntelligenceRuntime(context, _registry));
        context.Logger.Info("AI container runtime initialised. Project, experiment, training job, telemetry and artifact services are ready.");
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task ActivateAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <inheritdoc />
    public async Task DeactivateAsync(CancellationToken cancellationToken)
    {
        var runtime = _runtime;
        _runtime = null;
        if (runtime is null)
        {
            return;
        }

        MlIntelligenceRuntime.Detach(runtime.Context, runtime);
        await runtime.DisposeAsync().ConfigureAwait(false);
    }
}
