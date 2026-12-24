using System.Reflection;
using System.Text;
using AIO.Sdk.Skills;

namespace AioMcp.Plugins.MlIntelligence.Skills;

/// <summary>
/// Single source of truth for the root container's general AI development skills. Metadata lives
/// in code and detailed guidance lives in embedded Markdown so each skill loads independently.
/// </summary>
internal static class AiSkillCatalog
{
    private const string ResourcePrefix = "AioMcp.Plugins.MlIntelligence.Skills.Content.";
    private const string SkillVersion = "1.0.0";

    private const string ProjectCreate = "ai.project.create";
    private const string ProjectGet = "ai.project.get";
    private const string ProjectUpdate = "ai.project.update";
    private const string ProjectList = "ai.project.list";
    private const string DisciplineList = "ai.discipline.list";
    private const string FrameworkList = "ai.framework.list";
    private const string ExtensionList = "ai.extension.list";
    private const string DatasetAdd = "ai.dataset.add";
    private const string DatasetStatusSet = "ai.dataset.status.set";
    private const string DatasetList = "ai.dataset.list";
    private const string ArtifactRegister = "ai.artifact.register";
    private const string ArtifactList = "ai.artifact.list";
    private const string ExperimentCreate = "ai.experiment.create";
    private const string ExperimentGet = "ai.experiment.get";
    private const string ExperimentList = "ai.experiment.list";
    private const string ExperimentCompare = "ai.experiment.compare";
    private const string TrainingSubmit = "ai.training.submit";
    private const string TrainingStatus = "ai.training.status";
    private const string TrainingTelemetry = "ai.training.telemetry";
    private const string TrainingControl = "ai.training.control";
    private const string TrainingList = "ai.training.list";
    private const string EvaluationRun = "ai.evaluation.run";
    private const string BenchmarkRun = "ai.benchmark.run";
    private const string HardwareDiscover = "ai.hardware.discover";
    private const string DeploymentGuidance = "ai.deployment.guidance";
    private const string ResourceSearch = "ai.resource.search";
    private const string ResourceInspect = "ai.resource.inspect";

    private static readonly IReadOnlyList<AiSkillDefinition> Definitions =
    [
        Define("ai-development-fundamentals", "AI Development Fundamentals",
            "Entry point for building AI systems with the container: what machine learning is, supervised/unsupervised/reinforcement learning, training/validation/test data, features and representations, loss and optimisation, overfitting and underfitting, generalisation, evaluation, inference, hardware and cost realities, experiment design and reproducibility. Routes to focused skills and specialist sub-plugins.",
            ["ai", "fundamentals", "machine-learning", "overview", "routing"],
            ["Let's build an AI system: what should happen first?", "Explain machine learning and the terms I keep hearing", "Which AI skills or sub-plugins apply to my goal?"],
            ["Start by understanding the objective and constraints; do not jump to model code.", "Load only the focused skills and specialist discipline needed for the current stage.", "Explain decisions in plain language and be honest about effort, data and compute costs."],
            ["No prior skill is required; load this skill first when starting an AI project or when unsure which skill applies."],
            [], [ProjectGet, DisciplineList, FrameworkList, ExperimentList, HardwareDiscover], []),

        Define("ai-project-architecture", "AI Project Architecture and Lifecycle",
            "Turning an idea into an explicit, well-structured AI project: objectives and success criteria, baselines, architecture and component selection, data flow, lifecycle stages, project structure, configuration versioning and architectural decisions. Explains how to use the project capabilities and delegate specialist architecture depth to sub-plugins.",
            ["ai", "project", "architecture", "lifecycle", "design"],
            ["Scaffold a new AI project and explain its structure", "Choose an architecture and justify it to the user", "Decide which lifecycle stages this project needs"],
            ["State the objective, users, expected behaviour and measurable success criteria before choosing a model.", "Prefer the simplest architecture that can meet the objective and establish a baseline first.", "Do not silently make significant architectural decisions: present options, trade-offs and a recommendation."],
            ["Load ai-development-fundamentals first; use ai.discipline.list to find specialist architecture knowledge."],
            [], [ProjectCreate, ProjectGet, ProjectUpdate, DisciplineList, FrameworkList, ExperimentCreate], ["ai-development-fundamentals"]),

        Define("ai-guided-development", "Guided AI Development and Explanation",
            "How to guide a user through AI development so they understand what is happening: explaining architecture choices, component roles, information flow, what training changes, datasets, evaluation metrics and hardware limits at an appropriate level of detail; surfacing costs and uncertainty; presenting decisions instead of making them silently.",
            ["ai", "guidance", "explanation", "communication", "fundamentals"],
            ["Explain why this architecture was chosen", "Teach me what training actually does while we build", "Explain evaluation results and failures in plain language"],
            ["Explain meaningful decisions before or as you make them, using the user's apparent expertise to set depth.", "Ground explanations in the project's actual model, datasets, metrics and hardware rather than generic textbook summaries.", "Do not hide costs, failures or uncertainty; explain warnings, failures and what would change the conclusion."],
            ["Know the project state via ai.project.get and the user's objective before explaining."],
            [], [ProjectCreate, ProjectGet, FrameworkList, HardwareDiscover, TrainingStatus, ExperimentGet], ["ai-development-fundamentals"]),

        Define("ai-dataset-quality", "Datasets, Provenance and Data Quality",
            "Finding, evaluating and preparing datasets responsibly: provenance and licensing, representativeness and bias, label quality, duplicates, missing values, leakage, train/validation/test splits, class balance, preprocessing and augmentation, dataset versioning and external resource search with pagination. Uses the container dataset provenance capabilities.",
            ["ai", "dataset", "data-quality", "provenance", "leakage", "splits"],
            ["Search for a dataset and decide whether it is suitable", "Check my dataset for leakage and quality problems", "How should I split and version my data?"],
            ["Record provenance (provider, external id, revision, license) before use and explain licensing implications to the user.", "Prevent leakage: fit preprocessing on training data only and split before augmentation or feature engineering.", "A held-out test set is touched once, for final evaluation; use validation for tuning."],
            ["Know the task, target labels and deployment conditions; load ai-experiment-design for experiment context."],
            [], [ResourceSearch, ResourceInspect, DatasetAdd, DatasetStatusSet, DatasetList], []),

        Define("ai-experiment-design", "Experiment Design, Baselines and Comparison",
            "Designing experiments that can answer a question: clear hypothesis, simple baseline, changing one meaningful factor at a time, ablations, success metrics and stopping criteria, avoiding common confounds, and using experiment history and comparison capabilities to make decisions from evidence.",
            ["ai", "experiment", "design", "baseline", "comparison", "method"],
            ["Design an experiment to test an idea", "What baseline should I compare against?", "Compare my experiments and decide what to do next"],
            ["Every experiment needs a question, a baseline and a decision rule before it runs.", "Change one significant factor at a time; record everything that differs.", "Use ai.experiment.compare; do not claim an improvement from a single noisy metric without context."],
            ["Load ai-development-fundamentals; know the objective and available data."],
            [], [ExperimentCreate, ExperimentGet, ExperimentList, ExperimentCompare], ["ai-development-fundamentals"]),

        Define("ai-training-fundamentals", "Training Fundamentals and Background Jobs",
            "What training does and how to oversee it: loss functions, gradients, optimisers, learning rate, batch size, epochs and steps, underfitting and overfitting signals, validation monitoring, early stopping, checkpointing, telemetry interpretation, and operating background training jobs through submit/status/telemetry/control without assuming pause or resume support.",
            ["ai", "training", "loss", "optimisation", "telemetry", "background-jobs"],
            ["Start training in the background and explain what will happen", "My validation loss is rising while training loss falls - what does that mean?", "Pause, resume or cancel a training job"],
            ["Validate the configuration and surface warnings before submitting; explain that training may take a long time and consume significant compute.", "Training runs in the background: return the job id, confirm it started and continue helping the user; poll status/telemetry instead of blocking.", "Interpret telemetry trends (both losses, learning rate, throughput, utilisation) before recommending changes; never fabricate remaining-time or cost estimates."],
            ["Load ai-experiment-design and ai-hardware-and-resources; a specialist sub-plugin must provide the training executor."],
            [], [TrainingSubmit, TrainingStatus, TrainingTelemetry, TrainingControl, TrainingList, HardwareDiscover, FrameworkList], ["ai-experiment-design", "ai-hardware-and-resources"]),

        Define("ai-evaluation-fundamentals", "Evaluation, Metrics and Benchmarks",
            "Evaluating models honestly: choosing metrics that match the objective, accuracy/precision/recall/F1/ROC-AUC and their pitfalls, regression metrics, ranking and generation metrics, perplexity and task-specific scores, calibration, baselines, variance and uncertainty, small-sample warnings, benchmark limitations and interpreting evaluation results with the user.",
            ["ai", "evaluation", "metrics", "benchmarks", "interpretation"],
            ["Which metrics should I use and why?", "Explain my evaluation results", "Compare two models fairly"],
            ["Choose metrics from the objective and error costs, not from habit; explain what each metric rewards and ignores.", "Always compare against a baseline and report the evaluation data and sample size.", "Explain benchmarks with their conditions and limits; benchmark scores alone do not prove fitness for the user's task."],
            ["Load ai-experiment-design; establish the objective, held-out test data and baseline before evaluating."],
            [], [EvaluationRun, BenchmarkRun, ExperimentCompare, ExperimentGet, ArtifactRegister], ["ai-experiment-design"]),

        Define("ai-hardware-and-resources", "Hardware, Memory and Compute Realities",
            "Understanding compute requirements honestly: CPU vs GPU, memory capacity and bandwidth, accelerator backends (CUDA, ROCm, Metal), storage and I/O, which resource limits model size, batch size, sequence length and dataset size, when local hardware is sufficient, when external infrastructure becomes appropriate, and explaining time and cost trade-offs using actual discovered hardware.",
            ["ai", "hardware", "gpu", "memory", "scaling", "cost", "deployment"],
            ["Can my machine train this model?", "Why is training so slow or running out of memory?", "When should I move from local hardware to cloud GPUs?"],
            ["Run ai.hardware.discover and ai.deployment.guidance with concrete requirements; never assume a GPU exists and never promise feasibility on hardware you have not checked.", "CPU-only development is valid for small baselines and debugging; be explicit about what is practical.", "Explain which specific resource is limiting and the realistic options before recommending scale."],
            ["Load ai-development-fundamentals; gather model size, batch size and dataset size before assessing."],
            [], [HardwareDiscover, DeploymentGuidance, TrainingStatus], ["ai-development-fundamentals"]),

        Define("ai-experiment-reproducibility", "Reproducibility, Provenance and History",
            "Making AI results reproducible and traceable: random seeds and nondeterminism, pinned environments and dependencies, versioned configuration, dataset revisions and checksums, model and code versioning, logging every run, preserving hardware context, artifact provenance and using the experiment history, telemetry and comparison capabilities to reconstruct what happened.",
            ["ai", "reproducibility", "provenance", "versioning", "experiments", "seeds"],
            ["How do I make this experiment reproducible?", "What exactly produced this model artifact?", "Reconstruct why an earlier run succeeded or failed"],
            ["Record seeds, configuration, dataset revisions, model definition and environment for every meaningful run.", "Treat configuration as versioned input; avoid silent default changes between runs.", "A result is not reproducible just because a seed was recorded: verify nondeterministic and hardware-dependent operations where relevant."],
            ["Load ai-experiment-design; use ai.experiment.create and register artifacts with their job and experiment."],
            [], [ExperimentCreate, ExperimentGet, ExperimentCompare, ArtifactRegister, ArtifactList, TrainingList], ["ai-experiment-design"]),

        Define("ai-artifacts-and-deployment", "Model Artifacts, Packaging and Deployment Guidance",
            "Managing model outputs and planning delivery: checkpoints vs final models, tokenizers, configuration, evaluation reports and logs, artifact provenance and formats, packaging and inference environments, comparing local serving with managed platforms and self-hosted deployments, and explaining deployment trade-offs without provisioning infrastructure.",
            ["ai", "artifacts", "checkpoints", "deployment", "scaling", "inference"],
            ["What artifacts should I keep from this run?", "What would deploying this model involve?", "Explain checkpoints versus the final model"],
            ["Register checkpoints, final models, tokenizers, configs and reports with their experiment and job so they are traceable.", "Checkpoint selection matters: validate before choosing a final model and explain the choice.", "Use ai.deployment.guidance with real requirements; never claim a deployment happened unless a deployment provider executed it."],
            ["Load ai-guided-development and ai-hardware-and-resources; know the experiment and its artifacts via ai.experiment.get."],
            [], [ArtifactRegister, ArtifactList, ExperimentGet, DeploymentGuidance, ResourceSearch], ["ai-guided-development", "ai-hardware-and-resources"])
    ];

    /// <summary>All root skill identifiers in catalog order.</summary>
    public static IReadOnlyList<string> SkillIds { get; } = Definitions.Select(definition => definition.Id).ToList();

    public static IReadOnlyList<SkillDescriptor> DescribeAll()
    {
        var assembly = typeof(AiSkillCatalog).Assembly;
        return Definitions.Select(definition => Describe(definition, assembly)).ToList();
    }

    public static SkillDescriptor Describe(string id)
    {
        var definition = Definitions.FirstOrDefault(item => string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase));
        if (definition is null)
        {
            throw new KeyNotFoundException($"Unknown AI container skill '{id}'.");
        }

        return Describe(definition, typeof(AiSkillCatalog).Assembly);
    }

    private static SkillDescriptor Describe(AiSkillDefinition definition, Assembly assembly)
    {
        return new SkillDescriptor
        {
            Id = definition.Id,
            Name = definition.Name,
            Description = definition.Description,
            Instructions = LoadInstructions(definition, assembly),
            Version = SkillVersion,
            Prerequisites = definition.Prerequisites,
            RequiredCapabilities = definition.RequiredCapabilities,
            RecommendedCapabilities = definition.RecommendedCapabilities,
            Categories = definition.Categories,
            FileTypes = [],
            Examples = definition.Examples,
            WorkflowGuidance = definition.WorkflowGuidance,
            Dependencies = definition.Dependencies,
            Trusted = false
        };
    }

    private static string LoadInstructions(AiSkillDefinition definition, Assembly assembly)
    {
        var resourceName = ResourcePrefix + definition.Id + ".md";
        using var stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Embedded skill content '{resourceName}' was not found.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd().Trim();
    }

    private static AiSkillDefinition Define(
        string id,
        string name,
        string description,
        IReadOnlyList<string> categories,
        IReadOnlyList<string> examples,
        IReadOnlyList<string> workflowGuidance,
        IReadOnlyList<string> prerequisites,
        IReadOnlyList<string> requiredCapabilities,
        IReadOnlyList<string> recommendedCapabilities,
        IReadOnlyList<string> dependencies) =>
        new(id, name, description, categories, examples, workflowGuidance, prerequisites, requiredCapabilities, recommendedCapabilities, dependencies);
}

internal sealed record AiSkillDefinition(
    string Id,
    string Name,
    string Description,
    IReadOnlyList<string> Categories,
    IReadOnlyList<string> Examples,
    IReadOnlyList<string> WorkflowGuidance,
    IReadOnlyList<string> Prerequisites,
    IReadOnlyList<string> RequiredCapabilities,
    IReadOnlyList<string> RecommendedCapabilities,
    IReadOnlyList<string> Dependencies);
