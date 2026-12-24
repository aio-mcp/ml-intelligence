using System.Text.Json;
using AioMcp.MlIntelligence.Sdk;
using AIO.Sdk.Capabilities;
using AioMcp.MlIntelligence.Sdk.Eventing;
using AioMcp.MlIntelligence.Sdk.Models;
using AioMcp.Plugins.MlIntelligence.Runtime;

namespace AioMcp.Plugins.MlIntelligence.Capabilities;

internal sealed class ExperimentCreateCapability : AiCapabilityBase
{
    public override CapabilityDescriptor Describe() => new()
    {
        Id = CapabilityIds.ExperimentCreate,
        Name = "Create Experiment",
        Description =
            "Records a reproducible experiment in an AI project: objective, declarative model definition (architecture, components, data flow), dataset ids, hyperparameters, " +
            "configuration, seeds and tags. Captures a local hardware snapshot. Emits ai.model.initialised (when a model is supplied) and ai.experiment.created. " +
            "Before creating an experiment, explain the hypothesis, baseline and what will be measured.",
        Tags = ["ai", "experiment", "model", "architecture", "reproducibility", "create"],
        Categories = ["ai.development", "ai.development.fundamentals"],
        Inputs = ["experiment-definition"],
        Outputs = ["experiment-record"],
        Skills = ["ai-experiment-design", "ai-experiment-reproducibility", "ai-guided-development"],
        InputSchema = Schema("""
        {
          "type": "object",
          "required": ["name"],
          "properties": {
            "projectPath": { "type": "string", "default": "." },
            "name": { "type": "string", "description": "Experiment name." },
            "objective": { "type": "string", "description": "Hypothesis or question the experiment answers." },
            "disciplineId": { "type": "string", "description": "Defaults to the project discipline." },
            "frameworkId": { "type": "string", "description": "AI framework identifier from ai.framework.list. Defaults to the project frameworkId when omitted." },
            "model": {
              "type": "object",
              "required": ["id", "name"],
              "description": "Declarative model definition; framework-agnostic.",
              "properties": {
                "id": { "type": "string" },
                "name": { "type": "string" },
                "type": { "type": "string", "examples": ["transformer", "neural-network", "classical-ml"] },
                "architecture": { "type": "string", "description": "Concise architecture summary." },
                "description": { "type": "string" },
                "dataFlow": { "type": "string", "description": "How information flows from input to output." },
                "inputDescription": { "type": "string" },
                "outputDescription": { "type": "string" },
                "estimatedParameters": { "type": "integer" },
                "components": { "type": "array", "items": { "type": "object", "required": ["id", "name"], "properties": { "id": { "type": "string" }, "name": { "type": "string" }, "kind": { "type": "string" }, "description": { "type": "string" } } } },
                "configuration": { "type": "object" },
                "tags": { "type": "array", "items": { "type": "string" } }
              }
            },
            "datasetIds": { "type": "array", "items": { "type": "string" }, "description": "Ids of datasets registered in this project (from ai.dataset.add / ai.dataset.list)." },
            "hyperparameters": { "type": "object", "description": "Hyperparameters such as learningRate, batchSize, epochs." },
            "configuration": { "type": "object", "description": "Additional configuration not captured as hyperparameters." },
            "seeds": { "type": "array", "items": { "type": "integer" }, "description": "Random seeds for reproducibility." },
            "tags": { "type": "array", "items": { "type": "string" } }
          }
        }
        """),
        Permissions = [AioPermission.FileSystemRead, AioPermission.FileSystemWrite]
    };

    protected override async Task<CapabilityResult> ExecuteCoreAsync(MlIntelligenceRuntime runtime, CapabilityInvocation invocation, CancellationToken cancellationToken)
    {
        var paths = runtime.Projects.ResolvePaths(invocation.GetStringArgument("projectPath"));
        var project = await runtime.Projects.LoadAsync(paths, cancellationToken).ConfigureAwait(false);
        var name = RequireString(invocation, "name");
        var objective = OptionalString(invocation, "objective") ?? "";
        var disciplineId = OptionalString(invocation, "disciplineId") ?? (string.IsNullOrWhiteSpace(project.DisciplineId) ? null : project.DisciplineId);
        if (disciplineId is not null && !runtime.GetDisciplines().Any(item => string.Equals(item.Id, disciplineId, StringComparison.OrdinalIgnoreCase)))
        {
            throw new AiCapabilityException(
                AiErrorCodes.DisciplineNotFound,
                $"AI discipline '{disciplineId}' is not registered. Available disciplines: {string.Join(", ", runtime.GetDisciplines().Select(item => item.Id))}. Use ai.discipline.list to inspect registered disciplines.");
        }

        var frameworkId = OptionalString(invocation, "frameworkId") ?? project.FrameworkId;
        if (frameworkId is not null)
        {
            frameworkId = runtime.ResolveFramework(frameworkId, disciplineId).Id;
        }

        var model = OptionalObject<AiModelDefinition>(invocation, "model");
        if (model is not null)
        {
            if (string.IsNullOrWhiteSpace(model.Id) || string.IsNullOrWhiteSpace(model.Name))
            {
                throw new AiCapabilityException(AiErrorCodes.InvalidArguments, "Model 'id' and 'name' must be non-empty strings.");
            }

            model = model with { DisciplineId = model.DisciplineId ?? disciplineId };
        }

        var datasetIds = OptionalStringList(invocation, "datasetIds");
        var datasets = new List<AiDatasetReference>();
        if (datasetIds.Count > 0)
        {
            var registered = await runtime.Datasets.ListAsync(paths, cancellationToken).ConfigureAwait(false);
            foreach (var datasetId in datasetIds.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var record = registered.FirstOrDefault(item => string.Equals(item.Id, datasetId, StringComparison.OrdinalIgnoreCase));
                if (record is null)
                {
                    throw new AiCapabilityException(
                        AiErrorCodes.DatasetNotFound,
                        $"Dataset '{datasetId}' is not registered in project '{paths.RelativePath}'. Registered datasets: {(registered.Count == 0 ? "none" : string.Join(", ", registered.Select(item => item.Id)))}.");
                }

                datasets.Add(AiDatasetReference.FromRecord(record));
            }
        }

        var warnings = new List<string>();
        if (string.IsNullOrWhiteSpace(objective))
        {
            warnings.Add("No objective was recorded. State the hypothesis or question the experiment answers so results can be interpreted.");
        }

        if (model is not null && model.Components.Count == 0)
        {
            warnings.Add("The model definition lists no components. Describe the architecture components and data flow so the user understands how the model works.");
        }

        var now = DateTimeOffset.UtcNow;
        var experiment = new AiExperimentRecord
        {
            Id = AiIdentifiers.NewId("exp_"),
            ProjectId = project.Id,
            Name = name,
            Objective = objective,
            DisciplineId = disciplineId,
            FrameworkId = frameworkId,
            Model = model,
            Datasets = datasets,
            Hyperparameters = OptionalObjectMap(invocation, "hyperparameters"),
            Configuration = OptionalObjectMap(invocation, "configuration"),
            Seeds = OptionalIntList(invocation, "seeds"),
            Tags = OptionalStringList(invocation, "tags"),
            Status = AiExperimentStatuses.Created,
            CreatedAt = now,
            UpdatedAt = now,
            Hardware = await runtime.LocalHardware.DiscoverAsync(new AiResourceDiscoveryRequest { ProjectRootPath = paths.RootPath }, cancellationToken).ConfigureAwait(false)
        };

        await runtime.Experiments.SaveAsync(paths, experiment, cancellationToken).ConfigureAwait(false);

        if (model is not null)
        {
            await runtime.Events.PublishAsync(new AiModelInitialisedEvent
            {
                SourcePluginId = AiContainerSdkInfo.RootPluginId,
                ProjectId = project.Id,
                ExperimentId = experiment.Id,
                ModelId = model.Id,
                ModelName = model.Name,
                ModelType = model.Type,
                Architecture = model.Architecture,
                EstimatedParameters = model.EstimatedParameters
            }, paths.RootPath, cancellationToken).ConfigureAwait(false);
        }

        await runtime.Events.PublishAsync(new AiExperimentCreatedEvent
        {
            SourcePluginId = AiContainerSdkInfo.RootPluginId,
            ProjectId = project.Id,
            ExperimentId = experiment.Id,
            ExperimentName = experiment.Name,
            Objective = experiment.Objective,
            ModelId = model?.Id,
            FrameworkId = frameworkId,
            DatasetIds = datasets.Where(item => item.DatasetId is not null).Select(item => item.DatasetId!).ToList(),
            Hyperparameters = experiment.Hyperparameters,
            Seeds = experiment.Seeds
        }, paths.RootPath, cancellationToken).ConfigureAwait(false);

        return CapabilityResult.Ok(new
        {
            experiment,
            projectId = project.Id,
            warnings,
            nextSteps = new[]
            {
                "Explain the model architecture, dataset choices and hyperparameters to the user before training.",
                "Submit training with ai.training.submit (background job), then inspect telemetry with ai.training.status and ai.training.telemetry.",
                "Evaluate the finished experiment with ai.evaluation.run and compare runs with ai.experiment.compare."
            }
        }, warnings);
    }
}

internal sealed class ExperimentGetCapability : AiCapabilityBase
{
    public override CapabilityDescriptor Describe() => new()
    {
        Id = CapabilityIds.ExperimentGet,
        Name = "Get Experiment",
        Description = "Returns an experiment's full record together with its training job snapshots and registered artifacts.",
        Tags = ["ai", "experiment", "history", "inspect"],
        Categories = ["ai.development", "ai.development.fundamentals"],
        Inputs = ["experiment-id"],
        Outputs = ["experiment-record"],
        InputSchema = Schema("""
        {
          "type": "object",
          "required": ["experimentId"],
          "properties": {
            "projectPath": { "type": "string", "default": "." },
            "experimentId": { "type": "string" }
          }
        }
        """),
        Permissions = [AioPermission.FileSystemRead]
    };

    protected override async Task<CapabilityResult> ExecuteCoreAsync(MlIntelligenceRuntime runtime, CapabilityInvocation invocation, CancellationToken cancellationToken)
    {
        var paths = runtime.Projects.ResolvePaths(invocation.GetStringArgument("projectPath"));
        var project = await runtime.Projects.LoadAsync(paths, cancellationToken).ConfigureAwait(false);
        var experimentId = RequireString(invocation, "experimentId");
        var experiment = await runtime.Experiments.LoadAsync(paths, experimentId, cancellationToken).ConfigureAwait(false);
        var jobs = await runtime.Jobs.ListAsync(paths, experiment.Id, null, 100, cancellationToken).ConfigureAwait(false);
        var artifacts = (await runtime.Artifacts.ListAsync(paths, cancellationToken).ConfigureAwait(false))
            .Where(item => string.Equals(item.ExperimentId, experiment.Id, StringComparison.OrdinalIgnoreCase))
            .ToList();
        return CapabilityResult.Ok(new { projectId = project.Id, experiment, jobs, artifacts });
    }
}

internal sealed class ExperimentListCapability : AiCapabilityBase
{
    public override CapabilityDescriptor Describe() => new()
    {
        Id = CapabilityIds.ExperimentList,
        Name = "List Experiments",
        Description = "Lists experiments in an AI project with their status, objective, model identifier and evaluation counts, newest first.",
        Tags = ["ai", "experiment", "history", "list"],
        Categories = ["ai.development", "ai.development.fundamentals"],
        Inputs = ["project-path"],
        Outputs = ["experiment-list"],
        Skills = ["ai-experiment-reproducibility"],
        InputSchema = Schema("""
        {
          "type": "object",
          "properties": {
            "projectPath": { "type": "string", "default": "." },
            "status": { "type": "string", "enum": ["created", "training", "completed", "evaluated", "failed", "cancelled"] },
            "tag": { "type": "string" }
          }
        }
        """),
        Permissions = [AioPermission.FileSystemRead]
    };

    protected override async Task<CapabilityResult> ExecuteCoreAsync(MlIntelligenceRuntime runtime, CapabilityInvocation invocation, CancellationToken cancellationToken)
    {
        var paths = runtime.Projects.ResolvePaths(invocation.GetStringArgument("projectPath"));
        var project = await runtime.Projects.LoadAsync(paths, cancellationToken).ConfigureAwait(false);
        var status = OptionalString(invocation, "status");
        var tag = OptionalString(invocation, "tag");
        var experiments = (await runtime.Experiments.ListAsync(paths, cancellationToken).ConfigureAwait(false))
            .Where(item => status is null || string.Equals(item.Status, status, StringComparison.OrdinalIgnoreCase))
            .Where(item => tag is null || item.Tags.Contains(tag, StringComparer.OrdinalIgnoreCase))
            .Select(item => new
            {
                item.Id,
                item.Name,
                item.Objective,
                item.Status,
                item.DisciplineId,
                item.FrameworkId,
                modelId = item.Model?.Id,
                datasetIds = item.Datasets.Select(dataset => dataset.DatasetId).Where(id => id is not null).ToList(),
                item.Tags,
                item.CreatedAt,
                item.UpdatedAt,
                trainingJobs = item.TrainingJobIds.Count,
                evaluations = item.Evaluations.Count,
                benchmarks = item.Benchmarks.Count,
                artifacts = item.ArtifactIds.Count
            })
            .ToList();
        return CapabilityResult.Ok(new { projectId = project.Id, experiments, count = experiments.Count });
    }
}

internal sealed class ExperimentCompareCapability : AiCapabilityBase
{
    public override CapabilityDescriptor Describe() => new()
    {
        Id = CapabilityIds.ExperimentCompare,
        Name = "Compare Experiments",
        Description =
            "Compares experiments side by side: configuration, model, datasets, seeds, hardware, training duration, hyperparameters, evaluation metrics, benchmark scores, artifacts and failures. " +
            "Optionally pass experimentIds; otherwise all experiments in the project are compared.",
        Tags = ["ai", "experiment", "compare", "history", "metrics", "reproducibility"],
        Categories = ["ai.development", "ai.development.fundamentals"],
        Inputs = ["experiment-ids"],
        Outputs = ["experiment-comparison"],
        Skills = ["ai-experiment-design", "ai-experiment-reproducibility", "ai-evaluation-fundamentals"],
        InputSchema = Schema("""
        {
          "type": "object",
          "properties": {
            "projectPath": { "type": "string", "default": "." },
            "experimentIds": { "type": "array", "items": { "type": "string" }, "description": "Experiment ids to compare in order. Omit to compare all experiments." }
          }
        }
        """),
        Permissions = [AioPermission.FileSystemRead]
    };

    protected override async Task<CapabilityResult> ExecuteCoreAsync(MlIntelligenceRuntime runtime, CapabilityInvocation invocation, CancellationToken cancellationToken)
    {
        var paths = runtime.Projects.ResolvePaths(invocation.GetStringArgument("projectPath"));
        var project = await runtime.Projects.LoadAsync(paths, cancellationToken).ConfigureAwait(false);
        var requested = OptionalStringList(invocation, "experimentIds");
        var experiments = new List<AiExperimentRecord>();
        if (requested.Count > 0)
        {
            foreach (var id in requested)
            {
                experiments.Add(await runtime.Experiments.LoadAsync(paths, id, cancellationToken).ConfigureAwait(false));
            }
        }
        else
        {
            experiments.AddRange(await runtime.Experiments.ListAsync(paths, cancellationToken).ConfigureAwait(false));
        }

        var metricKeys = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var experiment in experiments)
        {
            foreach (var evaluation in experiment.Evaluations.Where(item => item.Success))
            {
                foreach (var key in evaluation.Metrics.Keys)
                {
                    metricKeys.Add(key);
                }
            }

            foreach (var benchmark in experiment.Benchmarks.Where(item => item.Success))
            {
                foreach (var key in benchmark.Scores.Keys)
                {
                    metricKeys.Add(key);
                }
            }
        }

        var rows = experiments.Select(experiment =>
        {
            var lastEvaluation = experiment.Evaluations.LastOrDefault(item => item.Success);
            var lastBenchmark = experiment.Benchmarks.LastOrDefault(item => item.Success);
            return new
            {
                experimentId = experiment.Id,
                experiment.Name,
                experiment.Objective,
                experiment.Status,
                modelId = experiment.Model?.Id,
                modelName = experiment.Model?.Name,
                modelArchitecture = experiment.Model?.Architecture,
                experiment.Seeds,
                experiment.Hyperparameters,
                datasetIds = experiment.Datasets.Select(item => item.DatasetId).Where(id => id is not null).ToList(),
                datasetResources = experiment.Datasets.Select(item => item.Resource).ToList(),
                experiment.TrainingDurationMs,
                trainingJobIds = experiment.TrainingJobIds,
                artifactIds = experiment.ArtifactIds,
                hardware = SummarizeHardware(experiment.Hardware),
                evaluationMetrics = lastEvaluation?.Metrics,
                evaluationSummary = lastEvaluation?.Summary,
                evaluationCount = experiment.Evaluations.Count,
                benchmarkScores = lastBenchmark?.Scores,
                benchmarkSummary = lastBenchmark?.Summary,
                benchmarkCount = experiment.Benchmarks.Count,
                evaluationMetricsByName = experiment.Evaluations
                    .Where(item => item.Success)
                    .Select(item => new { evaluationId = item.Id, providerId = item.ProviderId, item.Metrics })
                    .ToList(),
                experiment.Failure,
                experiment.CreatedAt,
                experiment.UpdatedAt
            };
        }).ToList();

        var warnings = new List<string>();
        if (rows.Count == 0)
        {
            warnings.Add("No experiments exist in this project yet.");
        }

        return CapabilityResult.Ok(new
        {
            projectId = project.Id,
            experiments = rows,
            count = rows.Count,
            metricKeys = metricKeys.ToList()
        }, warnings);
    }

    private static object? SummarizeHardware(AiResourceSnapshot? hardware) => hardware is null
        ? null
        : new
        {
            providerId = hardware.ProviderId,
            capturedAt = hardware.CapturedAt,
            operatingSystem = hardware.OperatingSystem,
            cpuArchitecture = hardware.Cpu?.Architecture,
            logicalCores = hardware.Cpu?.LogicalCores,
            memoryTotalBytes = hardware.Memory?.TotalBytes,
            gpuCount = hardware.Capabilities.Contains(AiResourceCapabilities.GpuInventory, StringComparer.OrdinalIgnoreCase) ? hardware.Gpus.Count : (int?)null,
            accelerationBackends = hardware.AccelerationBackends
        };
}
