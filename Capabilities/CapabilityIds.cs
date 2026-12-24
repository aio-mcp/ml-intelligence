namespace AioMcp.Plugins.MlIntelligence.Capabilities;

/// <summary>Stable identifiers of every capability contributed by the root AI container.</summary>
internal static class CapabilityIds
{
    public const string ProjectCreate = "ai.project.create";
    public const string ProjectGet = "ai.project.get";
    public const string ProjectUpdate = "ai.project.update";
    public const string ProjectList = "ai.project.list";

    public const string DisciplineList = "ai.discipline.list";
    public const string FrameworkList = "ai.framework.list";
    public const string ExtensionList = "ai.extension.list";

    public const string DatasetAdd = "ai.dataset.add";
    public const string DatasetStatusSet = "ai.dataset.status.set";
    public const string DatasetList = "ai.dataset.list";

    public const string ArtifactRegister = "ai.artifact.register";
    public const string ArtifactList = "ai.artifact.list";

    public const string ExperimentCreate = "ai.experiment.create";
    public const string ExperimentGet = "ai.experiment.get";
    public const string ExperimentList = "ai.experiment.list";
    public const string ExperimentCompare = "ai.experiment.compare";

    public const string TrainingSubmit = "ai.training.submit";
    public const string TrainingStatus = "ai.training.status";
    public const string TrainingTelemetry = "ai.training.telemetry";
    public const string TrainingControl = "ai.training.control";
    public const string TrainingList = "ai.training.list";

    public const string EvaluationRun = "ai.evaluation.run";
    public const string BenchmarkRun = "ai.benchmark.run";

    public const string HardwareDiscover = "ai.hardware.discover";
    public const string DeploymentGuidance = "ai.deployment.guidance";

    public const string ResourceSearch = "ai.resource.search";
    public const string ResourceInspect = "ai.resource.inspect";

    public static IReadOnlyList<string> All { get; } =
    [
        ProjectCreate, ProjectGet, ProjectUpdate, ProjectList,
        DisciplineList, FrameworkList, ExtensionList,
        DatasetAdd, DatasetStatusSet, DatasetList,
        ArtifactRegister, ArtifactList,
        ExperimentCreate, ExperimentGet, ExperimentList, ExperimentCompare,
        TrainingSubmit, TrainingStatus, TrainingTelemetry, TrainingControl, TrainingList,
        EvaluationRun, BenchmarkRun,
        HardwareDiscover, DeploymentGuidance,
        ResourceSearch, ResourceInspect
    ];
}
