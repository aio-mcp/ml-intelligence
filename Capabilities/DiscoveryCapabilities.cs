using AioMcp.MlIntelligence.Sdk;
using AIO.Sdk.Capabilities;
using AioMcp.MlIntelligence.Sdk.Abstractions;
using AioMcp.MlIntelligence.Sdk.Extensibility;
using AioMcp.MlIntelligence.Sdk.Models;
using AioMcp.Plugins.MlIntelligence.Runtime;

namespace AioMcp.Plugins.MlIntelligence.Capabilities;

internal sealed class DisciplineListCapability : AiCapabilityBase
{
    public override CapabilityDescriptor Describe() => new()
    {
        Id = CapabilityIds.DisciplineList,
        Name = "List AI Disciplines",
        Description =
            "Lists the AI disciplines registered with the container: the built-in 'foundations' discipline plus disciplines contributed by installed " +
            "specialist sub-plugins. Each entry shows the specialist categories, skills and capabilities to load for that discipline. Use this before " +
            "building an LLM, vision, audio or other specialist system so the right sub-plugin knowledge is used.",
        Tags = ["ai", "discipline", "skills", "routing", "discover", "specialist"],
        Categories = ["ai.development", "ai.development.fundamentals"],
        Inputs = ["query"],
        Outputs = ["ai-discipline-list"],
        Skills = ["ai-development-fundamentals", "ai-guided-development"],
        InputSchema = Schema("""
        {
          "type": "object",
          "properties": {
            "id": { "type": "string", "description": "Optional discipline identifier to inspect one discipline." }
          }
        }
        """),
        Permissions = []
    };

    protected override Task<CapabilityResult> ExecuteCoreAsync(MlIntelligenceRuntime runtime, CapabilityInvocation invocation, CancellationToken cancellationToken)
    {
        var id = OptionalString(invocation, "id");
        var disciplines = runtime.GetDisciplines();
        if (id is not null)
        {
            var match = disciplines.FirstOrDefault(item => string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase));
            if (match is null)
            {
                throw new AiCapabilityException(
                    AiErrorCodes.DisciplineNotFound,
                    $"AI discipline '{id}' is not registered. Available disciplines: {string.Join(", ", disciplines.Select(item => item.Id))}.");
            }

            disciplines = [match];
        }

        var templates = runtime.GetTemplates();
        var payload = disciplines.Select(discipline => new
        {
            id = discipline.Id,
            name = discipline.Name,
            description = discipline.Description,
            version = discipline.Version,
            source = string.Equals(discipline.Id, FoundationsDiscipline.Identifier, StringComparison.OrdinalIgnoreCase) ? "root" : "specialist",
            categories = discipline.Categories,
            skills = discipline.Skills,
            capabilities = discipline.Capabilities,
            tags = discipline.Tags,
            templates = templates
                .Where(template => template.DisciplineId == "*" || string.Equals(template.DisciplineId, discipline.Id, StringComparison.OrdinalIgnoreCase))
                .Select(template => template.Id)
                .ToList(),
            frameworks = runtime.GetFrameworks(discipline.Id).Select(framework => framework.Id).ToList()
        }).ToList();

        return Task.FromResult(CapabilityResult.Ok(new
        {
            disciplines = payload,
            count = payload.Count,
            guidance = payload.Count == 1
                ? new[] { "Only the built-in foundations discipline is registered. Install a specialist sub-plugin (LLM, vision, audio, ...) to add discipline-specific templates, training executors and skills." }
                : new[] { "Load the skills of the selected discipline before designing the architecture. Specialist skills add depth without loading every AI skill into the conversation." }
        }));
    }
}

internal sealed class FrameworkListCapability : AiCapabilityBase
{
    public override CapabilityDescriptor Describe() => new()
    {
        Id = CapabilityIds.FrameworkList,
        Name = "List AI Frameworks",
        Description =
            "Lists AI frameworks and runtimes registered by vendor and specialist plugins (for example PyTorch, TensorFlow, ONNX Runtime or a proprietary engine), " +
            "with discipline compatibility, supported accelerator backends, language bindings, training/inference support and related specialist skills. " +
            "Use this to ask the user which framework they want to use before creating a project, defining an architecture or submitting training; " +
            "a project can also stay framework-agnostic when no registered framework fits.",
        Tags = ["ai", "framework", "pytorch", "tensorflow", "onnx", "runtime", "vendor", "discover", "selection"],
        Categories = ["ai.development", "ai.development.fundamentals"],
        Inputs = ["query"],
        Outputs = ["ai-framework-list"],
        Skills = ["ai-project-architecture", "ai-guided-development", "ai-development-fundamentals"],
        InputSchema = Schema("""
        {
          "type": "object",
          "properties": {
            "disciplineId": { "type": "string", "description": "Only list frameworks that support this discipline." },
            "requiresTraining": { "type": "boolean", "description": "Only list frameworks that support training or fine-tuning." },
            "requiresInference": { "type": "boolean", "description": "Only list frameworks that support inference or serving." },
            "acceleratorBackend": { "type": "string", "description": "Only list frameworks that support this accelerator backend, for example cpu, cuda, rocm or metal." }
          }
        }
        """),
        Permissions = []
    };

    protected override Task<CapabilityResult> ExecuteCoreAsync(MlIntelligenceRuntime runtime, CapabilityInvocation invocation, CancellationToken cancellationToken)
    {
        var disciplineId = OptionalString(invocation, "disciplineId");
        var requiresTraining = OptionalBool(invocation, "requiresTraining") ?? false;
        var requiresInference = OptionalBool(invocation, "requiresInference") ?? false;
        var acceleratorBackend = OptionalString(invocation, "acceleratorBackend");

        var all = runtime.Extensions.GetAll<IAiFramework>();
        var frameworks = all
            .Where(framework => string.IsNullOrWhiteSpace(disciplineId) || MlIntelligenceRuntime.MatchesDiscipline(framework.Disciplines, disciplineId))
            .Where(framework => !requiresTraining || framework.SupportsTraining)
            .Where(framework => !requiresInference || framework.SupportsInference)
            .Where(framework => acceleratorBackend is null || framework.SupportedAcceleratorBackends.Contains(acceleratorBackend, StringComparer.OrdinalIgnoreCase))
            .ToList();

        var payload = frameworks.Select(framework => new
        {
            id = framework.Id,
            name = framework.Name,
            description = framework.Description,
            version = framework.Version,
            disciplines = framework.Disciplines,
            categories = framework.Categories,
            languageBindings = framework.LanguageBindings,
            acceleratorBackends = framework.SupportedAcceleratorBackends,
            supportsTraining = framework.SupportsTraining,
            supportsInference = framework.SupportsInference,
            skills = framework.Skills,
            capabilities = framework.Capabilities
        }).ToList();

        var registered = runtime.Extensions.Snapshot().Where(item => item.Kind == AiExtensionKinds.Framework).ToList();
        var guidance = new List<string>();
        if (payload.Count == 0)
        {
            guidance.Add(all.Count == 0
                ? "No AI frameworks are registered. The SDK is framework-agnostic and the project can stay framework-agnostic; install a framework/vendor plugin to add PyTorch, TensorFlow, ONNX or another runtime."
                : "No registered frameworks match the filters. Adjust the filters, or keep the project framework-agnostic.");
        }
        else
        {
            guidance.Add("Ask the user which framework they want to use before creating the project or defining the architecture. Present the matching frameworks with a short explanation of fit, supported accelerators and trade-offs, and record the choice as frameworkId on ai.project.create or ai.project.update.");
        }

        return Task.FromResult(CapabilityResult.Ok(new
        {
            frameworks = payload,
            count = payload.Count,
            registeredCount = all.Count,
            owners = registered.Where(item => payload.Any(entry => entry.id == item.Extension.Id))
                .ToDictionary(item => item.Extension.Id, item => item.OwnerPluginId ?? "", StringComparer.OrdinalIgnoreCase),
            guidance
        }));
    }
}

internal sealed class ExtensionListCapability : AiCapabilityBase
{
    private static readonly string[] Kinds =
    [
        AiExtensionKinds.Discipline,
        AiExtensionKinds.Framework,
        AiExtensionKinds.ProjectProvider,
        AiExtensionKinds.ProjectTemplate,
        AiExtensionKinds.TrainingExecutor,
        AiExtensionKinds.EvaluationProvider,
        AiExtensionKinds.BenchmarkProvider,
        AiExtensionKinds.ResourceProvider,
        AiExtensionKinds.ModelArtifactProvider,
        AiExtensionKinds.ExternalApiProvider,
        AiExtensionKinds.DeploymentProvider,
        AiExtensionKinds.ObservabilityProvider
    ];

    public override CapabilityDescriptor Describe() => new()
    {
        Id = CapabilityIds.ExtensionList,
        Name = "List AI Container Extensions",
        Description =
            "Lists extensions registered with the AI container: built-in and specialist disciplines, project templates (with parameters), training executors, " +
            "evaluation/benchmark providers, resource providers, artifact providers, external resource API providers, deployment providers and observability providers. " +
            "Use kind to narrow the list, for example kind='external-api-provider' before ai.resource.search or kind='training-executor' before ai.training.submit.",
        Tags = ["ai", "extension", "plugin", "provider", "discover", "template", "executor"],
        Categories = ["ai.development", "ai.development.fundamentals"],
        Inputs = ["query"],
        Outputs = ["ai-extension-list"],
        InputSchema = Schema("""
        {
          "type": "object",
          "properties": {
            "kind": {
              "type": "string",
              "enum": ["discipline", "framework", "project-provider", "project-template", "training-executor", "evaluation-provider", "benchmark-provider", "resource-provider", "model-artifact-provider", "external-api-provider", "deployment-provider", "observability-provider"],
              "description": "Optional extension kind filter."
            }
          }
        }
        """),
        Permissions = []
    };

    protected override Task<CapabilityResult> ExecuteCoreAsync(MlIntelligenceRuntime runtime, CapabilityInvocation invocation, CancellationToken cancellationToken)
    {
        var kindFilter = OptionalString(invocation, "kind");
        if (kindFilter is not null)
        {
            kindFilter = RequireOneOf(kindFilter, Kinds, "kind");
        }

        var entries = new List<object>();
        if (kindFilter is null || kindFilter == AiExtensionKinds.Discipline)
        {
            entries.Add(new
            {
                kind = AiExtensionKinds.Discipline,
                id = runtime.Foundations.Id,
                name = runtime.Foundations.Name,
                description = runtime.Foundations.Description,
                version = runtime.Foundations.Version,
                ownerPluginId = AiContainerSdkInfo.RootPluginId,
                builtIn = true,
                details = (object)new
                {
                    disciplineId = runtime.Foundations.Id,
                    categories = runtime.Foundations.Categories,
                    skills = runtime.Foundations.Skills,
                    capabilities = runtime.Foundations.Capabilities,
                    tags = runtime.Foundations.Tags
                }
            });
        }

        if (kindFilter is null || kindFilter == AiExtensionKinds.ProjectTemplate)
        {
            foreach (var template in runtime.BuiltInTemplates)
            {
                entries.Add(TemplateEntry(template, builtIn: true));
            }
        }

        foreach (var registered in runtime.Extensions.Snapshot())
        {
            if (kindFilter is not null && !string.Equals(registered.Kind, kindFilter, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (registered.Kind == AiExtensionKinds.ProjectTemplate && runtime.BuiltInTemplates.Any(item => string.Equals(item.Id, registered.Extension.Id, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            entries.Add(new
            {
                kind = registered.Kind,
                id = registered.Extension.Id,
                name = registered.Extension.Name,
                description = registered.Extension.Description,
                version = registered.Extension.Version,
                ownerPluginId = registered.OwnerPluginId,
                builtIn = false,
                details = DescribeDetails(registered.Extension)
            });
        }

        return Task.FromResult(CapabilityResult.Ok(new
        {
            kind = kindFilter ?? "all",
            count = entries.Count,
            extensions = entries
        }));
    }

    private static object TemplateEntry(IAiProjectTemplate template, bool builtIn) => new
    {
        kind = AiExtensionKinds.ProjectTemplate,
        id = template.Id,
        name = template.Name,
        description = template.Description,
        version = template.Version,
        ownerPluginId = builtIn ? "aio.ml-intelligence" : null,
        builtIn,
        details = (object)new
        {
            disciplineId = template.DisciplineId,
            parameters = template.Parameters
        }
    };

    private static object DescribeDetails(IAiExtension extension) => extension switch
    {
        IAiDiscipline discipline => new { categories = discipline.Categories, skills = discipline.Skills, capabilities = discipline.Capabilities, tags = discipline.Tags },
        IAiFramework framework => new
        {
            disciplines = framework.Disciplines,
            categories = framework.Categories,
            languageBindings = framework.LanguageBindings,
            acceleratorBackends = framework.SupportedAcceleratorBackends,
            supportsTraining = framework.SupportsTraining,
            supportsInference = framework.SupportsInference,
            skills = framework.Skills,
            capabilities = framework.Capabilities
        },
        IAiProjectTemplate template => new { disciplineId = template.DisciplineId, parameters = template.Parameters },
        IAiProjectProvider provider => new { disciplines = provider.Disciplines },
        IAiTrainingJobExecutor executor => new { disciplines = executor.Disciplines },
        IAiEvaluationProvider provider => new { disciplines = provider.Disciplines, metrics = provider.Metrics },
        IAiBenchmarkProvider provider => new { disciplines = provider.Disciplines, benchmarks = provider.Benchmarks },
        IAiResourceProvider provider => new { resourceKinds = provider.ResourceKinds },
        IAiModelArtifactProvider provider => new { artifactKinds = provider.ArtifactKinds },
        IAiExternalApiProvider provider => new { resourceTypes = provider.ResourceTypes },
        IAiDeploymentProvider provider => new { targets = provider.Targets },
        _ => new { }
    };
}
