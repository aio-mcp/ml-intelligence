using System.Text;
using System.Text.Json;
using AioMcp.MlIntelligence.Sdk.Abstractions;
using AioMcp.MlIntelligence.Sdk.Models;
using AioMcp.Plugins.MlIntelligence.Capabilities;
using AioMcp.Plugins.MlIntelligence.Skills;

namespace AioMcp.Plugins.MlIntelligence.Runtime;

/// <summary>Built-in discipline representing the root container's general AI engineering foundations.</summary>
internal sealed class FoundationsDiscipline : IAiDiscipline
{
    public const string Identifier = "foundations";

    public string Id => Identifier;

    public string Name => "AI Development Foundations";

    public string Description =>
        "General AI and machine-learning engineering fundamentals owned by the root container: project lifecycle, guided development, " +
        "dataset quality, experiment design, training and evaluation fundamentals, hardware awareness, reproducibility, artifacts and deployment guidance. " +
        "Specialist depth lives in separate sub-plugins.";

    public string Version => "1.0.0";

    public IReadOnlyList<string> Categories => ["ai.development", "ai.development.fundamentals"];

    public IReadOnlyList<string> Skills => AiSkillCatalog.SkillIds;

    public IReadOnlyList<string> Capabilities =>
    [
        CapabilityIds.ProjectCreate, CapabilityIds.ProjectGet, CapabilityIds.ProjectUpdate, CapabilityIds.ProjectList,
        CapabilityIds.DisciplineList, CapabilityIds.FrameworkList, CapabilityIds.ExtensionList,
        CapabilityIds.DatasetAdd, CapabilityIds.DatasetStatusSet, CapabilityIds.DatasetList,
        CapabilityIds.ArtifactRegister, CapabilityIds.ArtifactList,
        CapabilityIds.ExperimentCreate, CapabilityIds.ExperimentGet, CapabilityIds.ExperimentList, CapabilityIds.ExperimentCompare,
        CapabilityIds.TrainingSubmit, CapabilityIds.TrainingStatus, CapabilityIds.TrainingTelemetry, CapabilityIds.TrainingControl, CapabilityIds.TrainingList,
        CapabilityIds.EvaluationRun, CapabilityIds.BenchmarkRun,
        CapabilityIds.HardwareDiscover, CapabilityIds.DeploymentGuidance,
        CapabilityIds.ResourceSearch, CapabilityIds.ResourceInspect
    ];

    public IReadOnlyList<string> Tags =>
        ["ai", "ml", "machine-learning", "fundamentals", "lifecycle", "experiments", "training", "evaluation", "reproducibility"];
}

/// <summary>
/// Framework-agnostic default project template. It scaffolds the common AI project structure and
/// documentation without assuming any ML framework; specialist templates add framework specifics.
/// </summary>
internal sealed class FoundationsProjectTemplate : IAiProjectTemplate
{
    public const string Identifier = "foundations";

    public string Id => Identifier;

    public string Name => "AI Project Foundations";

    public string Description =>
        "Creates the standard .aio-ai metadata directories, src/, tests/, configuration/ and concise engineering documentation. " +
        "Framework-agnostic and safe to apply inside an existing directory: existing files are kept unless a template marks them overwriteable.";

    public string Version => "1.0.0";

    public string DisciplineId => "*";

    public IReadOnlyList<AiTemplateParameter> Parameters =>
    [
        new()
        {
            Name = "sampleConfig",
            Description = "Create configuration/training.example.json with a starting, framework-agnostic experiment configuration.",
            Required = false,
            DefaultValue = "true",
            Type = "boolean"
        }
    ];

    public AiProjectTemplatePlan Plan(AiProjectTemplateRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var includeSampleConfig = !request.Parameters.TryGetValue("sampleConfig", out var raw) ||
                                  !(raw.Equals("false", StringComparison.OrdinalIgnoreCase) || raw == "0" || raw.Equals("no", StringComparison.OrdinalIgnoreCase));

        var files = new List<AiTemplateFile>
        {
            new()
            {
                Path = "README.md",
                Description = "Project overview, objective, lifecycle and engineering principles.",
                Content = BuildReadme(request)
            },
            new()
            {
                Path = ".aio-ai/README.md",
                Description = "Explains container-managed metadata.",
                Content = BuildControlReadme()
            },
            new()
            {
                Path = "configuration/README.md",
                Description = "Configuration and versioning guidance.",
                Content = BuildConfigurationReadme()
            },
            new()
            {
                Path = "src/README.md",
                Description = "Implementation location note.",
                Content = "# Source\n\nPlace data pipelines, model definitions and training code here. The root AI container is framework-agnostic; install a specialist plugin for framework-specific scaffolds, and load the matching discipline skills before implementing.\n"
            },
            new()
            {
                Path = "tests/README.md",
                Description = "Testing guidance location note.",
                Content = "# Tests\n\nAdd deterministic data validation, preprocessing and leakage checks, model shape and metric tests, and evaluation regression tests. Prefer fast unit tests; keep long training runs outside the unit-test suite and record them as experiments.\n"
            }
        };

        if (includeSampleConfig)
        {
            files.Add(new AiTemplateFile
            {
                Path = "configuration/training.example.json",
                Description = "Starting framework-agnostic training configuration.",
                Content = BuildSampleConfig(request)
            });
        }

        var configuration = new Dictionary<string, JsonElement>
        {
            ["template"] = JsonSerializer.SerializeToElement(Identifier, AioJson.Options),
            ["sampleConfig"] = JsonSerializer.SerializeToElement(includeSampleConfig, AioJson.Options)
        };

        return new AiProjectTemplatePlan
        {
            Directories = AiProjectPaths.StandardDirectories.ToList(),
            Files = files,
            Configuration = configuration,
            Stages = [],
            Notes =
            [
                "The scaffold is intentionally framework-agnostic. Install and use the specialist sub-plugin for your discipline to add framework-specific templates, training executors and skills.",
                "Existing files are not overwritten. Review created files and commit them to version control."
            ]
        };
    }

    private static string BuildReadme(AiProjectTemplateRequest request)
    {
        var builder = new StringBuilder();
        var title = string.IsNullOrWhiteSpace(request.Name) ? "AI Project" : request.Name;
        builder.AppendLine($"# {title}");
        builder.AppendLine();
        builder.AppendLine(string.IsNullOrWhiteSpace(request.Objective)
            ? "> **Objective:** _not yet stated._ Record the problem, the users, the expected behaviour and how success will be measured before writing model code."
            : $"> **Objective:** {request.Objective.Trim()}");
        builder.AppendLine();
        if (!string.IsNullOrWhiteSpace(request.Description))
        {
            builder.AppendLine(request.Description.Trim());
            builder.AppendLine();
        }

        builder.AppendLine($"- **Project ID:** `{request.ProjectId}`");
        builder.AppendLine($"- **Discipline:** `{(string.IsNullOrWhiteSpace(request.DisciplineId) ? FoundationsDiscipline.Identifier : request.DisciplineId)}`");
        if (!string.IsNullOrWhiteSpace(request.FrameworkId))
        {
            builder.AppendLine($"- **Framework:** `{request.FrameworkId}`");
        }

        builder.AppendLine();
        builder.AppendLine("## Lifecycle");
        builder.AppendLine();
        builder.AppendLine("This project follows the AI container lifecycle. Stages are checkpoints, not gates; not every project needs every stage:");
        builder.AppendLine();
        var order = 1;
        foreach (var stage in AiProjectStages.GetDefaultDefinitions())
        {
            builder.AppendLine($"{order++}. **{stage.Name}** (`{stage.Id}`) — {stage.Description}");
        }

        builder.AppendLine();
        builder.AppendLine("Use `ai.project.update` to record stage progress and architectural decisions as the project advances.");
        builder.AppendLine();
        builder.AppendLine("## Structure");
        builder.AppendLine();
        builder.AppendLine("```text");
        builder.AppendLine("my-ai-project/");
        builder.AppendLine("├── .aio-ai/            # Container-managed metadata (do not commit large artifacts, datasets or checkpoints)");
        builder.AppendLine("│   ├── project.json    # Project definition and lifecycle state");
        builder.AppendLine("│   ├── experiments/    # Experiment definitions and history");
        builder.AppendLine("│   ├── runs/           # Background job state and telemetry");
        builder.AppendLine("│   ├── artifacts/      # Artifact index and registered outputs");
        builder.AppendLine("│   ├── datasets/       # Dataset references and provenance");
        builder.AppendLine("│   ├── checkpoints/    # Training checkpoints");
        builder.AppendLine("│   └── telemetry/      # Event and telemetry logs");
        builder.AppendLine("├── src/                # Implementation code");
        builder.AppendLine("├── tests/              # Automated tests and data checks");
        builder.AppendLine("├── configuration/      # Versioned configuration");
        builder.AppendLine("└── README.md");
        builder.AppendLine("```");
        builder.AppendLine();
        builder.AppendLine("## Engineering principles");
        builder.AppendLine();
        builder.AppendLine("- State an explicit objective and success metric before modelling.");
        builder.AppendLine("- Establish a simple baseline before increasing complexity.");
        builder.AppendLine("- Keep train/validation/test splits separate and prevent data leakage.");
        builder.AppendLine("- Version configurations, record random seeds and pin dataset/model revisions.");
        builder.AppendLine("- Evaluate on held-out data with metrics appropriate to the task; explain what each metric means.");
        builder.AppendLine("- Monitor training telemetry and interpret learning curves instead of only reporting a final loss.");
        builder.AppendLine("- Check hardware limits honestly: training time and cost grow with model and dataset size.");
        builder.AppendLine("- Register artifacts with their experiment and training job so results are traceable.");
        builder.AppendLine();
        builder.AppendLine("## Working with the AI container");
        builder.AppendLine();
        builder.AppendLine("- Load general AI skills such as `ai-development-fundamentals`, `ai-guided-development` and the focused skill for the current stage.");
        builder.AppendLine("- Use `ai.discipline.list` to discover specialist sub-plugins for LLM, vision, audio or other disciplines and load their skills.");
        builder.AppendLine("- Use `ai.project.get` to inspect lifecycle state, `ai.hardware.discover` before choosing training scale, and `ai.training.submit` for background training.");
        return builder.ToString();
    }

    private static string BuildControlReadme() => """
        # .aio-ai

        This directory is managed by the AIO MCP AI container (`aio.ml-intelligence`). It stores project metadata, experiment history, background job state and telemetry in JSON/JSONL so that LLM sessions and future integrations can inspect them.

        - Edit `project.json` through `ai.project.update`, not by hand.
        - Register datasets and artifacts through container capabilities so provenance is preserved.
        - Do not store secrets in this directory.
        - Consider ignoring large `runs/`, `artifacts/` and `checkpoints/` content in version control while keeping `project.json`, experiment definitions and configuration versioned.
        """;

    private static string BuildConfigurationReadme() => """
        # Configuration

        Keep configuration explicit and versioned:

        - Use one configuration file per meaningful experiment and record it in the experiment definition as well.
        - Capture hyperparameters, random seeds, dataset revisions and model architecture choices.
        - Never place API tokens or credentials in configuration files; use environment variables or an approved secret store.
        - Avoid silently changing defaults between runs; record what changed and why.
        """;

    private static string BuildSampleConfig(AiProjectTemplateRequest request) =>
        JsonSerializer.Serialize(new
        {
            description = "Framework-agnostic starting point. Replace placeholder values and record the configuration with ai.experiment.create.",
            seeds = new[] { 42 },
            training = new
            {
                epochs = 10,
                batchSize = 32,
                learningRate = 0.001,
                optimizer = "adamw"
            },
            data = new
            {
                splits = new[] { "train", "validation", "test" }
            },
            evaluation = new
            {
                metrics = Array.Empty<string>()
            }
        }, new JsonSerializerOptions { WriteIndented = true }) + "\n";
}
