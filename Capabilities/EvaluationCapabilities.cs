using AioMcp.MlIntelligence.Sdk;
using AioMcp.MlIntelligence.Sdk.Abstractions;
using AIO.Sdk.Capabilities;
using AioMcp.MlIntelligence.Sdk.Eventing;
using AioMcp.MlIntelligence.Sdk.Models;
using AioMcp.Plugins.MlIntelligence.Runtime;

namespace AioMcp.Plugins.MlIntelligence.Capabilities;

internal sealed class EvaluationRunCapability : AiCapabilityBase
{
    public override CapabilityDescriptor Describe() => new()
    {
        Id = CapabilityIds.EvaluationRun,
        Name = "Run Model Evaluation",
        Description =
            "Invokes a registered evaluation provider (from a specialist sub-plugin) for an experiment and records the result in experiment history. " +
            "Emits ai.evaluation.started and ai.evaluation.completed or ai.evaluation.failed. No evaluation provider is bundled with the root container: " +
            "install a specialist sub-plugin that implements the SDK evaluation contract, and explain the metrics and their meaning to the user.",
        Tags = ["ai", "evaluation", "metrics", "provider", "experiment"],
        Categories = ["ai.development", "ai.development.fundamentals"],
        Inputs = ["evaluation-request"],
        Outputs = ["evaluation-result"],
        Skills = ["ai-evaluation-fundamentals", "ai-guided-development"],
        InputSchema = Schema("""
        {
          "type": "object",
          "required": ["experimentId"],
          "properties": {
            "projectPath": { "type": "string", "default": "." },
            "experimentId": { "type": "string" },
            "providerId": { "type": "string", "description": "Evaluation provider id. Optional when exactly one provider matches the discipline." },
            "metrics": { "type": "array", "items": { "type": "string" }, "description": "Requested metrics. Empty uses the provider defaults." },
            "parameters": { "type": "object", "description": "Provider-specific evaluation parameters." },
            "trainingJobId": { "type": "string", "description": "Optional training job to associate with the evaluation." }
          }
        }
        """),
        Permissions = [AioPermission.FileSystemRead, AioPermission.FileSystemWrite]
    };

    protected override async Task<CapabilityResult> ExecuteCoreAsync(MlIntelligenceRuntime runtime, CapabilityInvocation invocation, CancellationToken cancellationToken)
    {
        var paths = runtime.Projects.ResolvePaths(invocation.GetStringArgument("projectPath"));
        var project = await runtime.Projects.LoadAsync(paths, cancellationToken).ConfigureAwait(false);
        var experimentId = RequireString(invocation, "experimentId");
        var experiment = await runtime.Experiments.LoadAsync(paths, experimentId, cancellationToken).ConfigureAwait(false);
        var disciplineId = experiment.DisciplineId ?? (string.IsNullOrWhiteSpace(project.DisciplineId) ? null : project.DisciplineId);
        var providerId = OptionalString(invocation, "providerId");
        var provider = ProviderResolver.Resolve(runtime.Extensions.GetAll<IAiEvaluationProvider>(), providerId, disciplineId, "evaluation");
        var trainingJobId = OptionalString(invocation, "trainingJobId");
        if (trainingJobId is not null)
        {
            var job = await runtime.Jobs.GetAsync(paths, trainingJobId, cancellationToken).ConfigureAwait(false);
            if (!string.Equals(job.Definition.ExperimentId, experiment.Id, StringComparison.OrdinalIgnoreCase))
            {
                throw new AiCapabilityException(AiErrorCodes.InvalidArguments, $"Training job '{trainingJobId}' belongs to experiment '{job.Definition.ExperimentId}', not '{experiment.Id}'.");
            }
        }

        var allArtifacts = await runtime.Artifacts.ListAsync(paths, cancellationToken).ConfigureAwait(false);
        var artifacts = experiment.ArtifactIds
            .Select(id => allArtifacts.FirstOrDefault(item => string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase)))
            .Where(item => item is not null)
            .Select(item => item!)
            .ToList();

        var evaluationId = AiIdentifiers.NewId("eval_");
        var startedAt = DateTimeOffset.UtcNow;
        var metrics = OptionalStringList(invocation, "metrics");
        var request = new AiEvaluationRequest
        {
            ProjectId = project.Id,
            ProjectRootPath = paths.RootPath,
            ExperimentId = experiment.Id,
            Model = experiment.Model,
            Artifacts = artifacts,
            Datasets = experiment.Datasets,
            Metrics = metrics,
            Parameters = OptionalObjectMap(invocation, "parameters"),
            TrainingJobId = trainingJobId
        };

        await runtime.Events.PublishAsync(new AiEvaluationStartedEvent
        {
            SourcePluginId = AiContainerSdkInfo.RootPluginId,
            ProjectId = project.Id,
            ExperimentId = experiment.Id,
            EvaluationId = evaluationId,
            ProviderId = provider.Id,
            Metrics = metrics
        }, paths.RootPath, cancellationToken).ConfigureAwait(false);

        AiEvaluationResult normalized;
        AiFailure? failure = null;
        try
        {
            var raw = await provider.EvaluateAsync(request, cancellationToken).ConfigureAwait(false);
            if (raw is null)
            {
                failure = ProviderResolver.BuildFailure("evaluation", AiErrorCodes.ProviderFailed, $"Evaluation provider '{provider.Id}' returned no result.", project.Id, experiment.Id, trainingJobId);
                normalized = new AiEvaluationResult { Id = evaluationId, ExperimentId = experiment.Id, ProviderId = provider.Id, Success = false, Failure = failure };
            }
            else
            {
                var completedAt = raw.CompletedAt ?? DateTimeOffset.UtcNow;
                normalized = raw with
                {
                    Id = evaluationId,
                    ExperimentId = experiment.Id,
                    ProviderId = provider.Id,
                    StartedAt = raw.StartedAt == default ? startedAt : raw.StartedAt,
                    CompletedAt = completedAt,
                    DurationMs = raw.DurationMs ?? Math.Max(0, (long)(completedAt - (raw.StartedAt == default ? startedAt : raw.StartedAt)).TotalMilliseconds)
                };
                if (!normalized.Success)
                {
                    failure = ProviderResolver.NormalizeFailure(normalized.Failure, "evaluation", AiErrorCodes.EvaluationFailed,
                        $"Evaluation provider '{provider.Id}' reported an unsuccessful evaluation.", project.Id, experiment.Id, trainingJobId);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (AiProviderException ex)
        {
            failure = ProviderResolver.BuildFailure("evaluation", ex.ErrorCode, $"Evaluation provider '{provider.Id}' failed: {ex.Message}", project.Id, experiment.Id, trainingJobId, ex.Retryable);
            normalized = new AiEvaluationResult { Id = evaluationId, ExperimentId = experiment.Id, ProviderId = provider.Id, Success = false, Failure = failure, StartedAt = startedAt, CompletedAt = DateTimeOffset.UtcNow };
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            failure = ProviderResolver.BuildFailure("evaluation", AiErrorCodes.EvaluationFailed, $"Evaluation provider '{provider.Id}' failed: {ex.Message}", project.Id, experiment.Id, trainingJobId);
            normalized = new AiEvaluationResult { Id = evaluationId, ExperimentId = experiment.Id, ProviderId = provider.Id, Success = false, Failure = failure, StartedAt = startedAt, CompletedAt = DateTimeOffset.UtcNow };
        }

        var warnings = normalized.Warnings.ToList();
        if (normalized.DurationMs is null)
        {
            normalized = normalized with { DurationMs = Math.Max(0, (long)((normalized.CompletedAt ?? DateTimeOffset.UtcNow) - normalized.StartedAt).TotalMilliseconds) };
        }

        var artifactWarnings = new List<string>();
        var artifactIds = new List<string>();
        foreach (var registration in normalized.Artifacts)
        {
            try
            {
                var artifact = await runtime.Artifacts.RegisterAsync(paths, project.Id, registration, experiment.Id, trainingJobId, cancellationToken).ConfigureAwait(false);
                artifactIds.Add(artifact.Id);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                artifactWarnings.Add($"Evaluation artifact '{registration.Path}' could not be registered: {ex.Message}");
            }
        }

        warnings.AddRange(artifactWarnings);
        normalized = normalized with { Warnings = warnings };

        var updatedExperiment = await runtime.Experiments.UpdateAsync(paths, experiment.Id, existing =>
        {
            var withEvaluation = existing with
            {
                Evaluations = existing.Evaluations.Append(normalized).ToList(),
                ArtifactIds = existing.ArtifactIds.Concat(artifactIds).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
                Warnings = existing.Warnings.Concat(warnings).Distinct(StringComparer.Ordinal).ToList()
            };
            if (normalized.Success)
            {
                return withEvaluation.Status == AiExperimentStatuses.Training
                    ? withEvaluation
                    : withEvaluation with { Status = AiExperimentStatuses.Evaluated, Failure = null };
            }

            return withEvaluation with { Failure = failure };
        }, cancellationToken).ConfigureAwait(false);

        if (normalized.Success)
        {
            await runtime.Events.PublishAsync(new AiEvaluationCompletedEvent
            {
                SourcePluginId = AiContainerSdkInfo.RootPluginId,
                ProjectId = project.Id,
                ExperimentId = experiment.Id,
                EvaluationId = evaluationId,
                ProviderId = provider.Id,
                Metrics = normalized.Metrics,
                Summary = normalized.Summary,
                DurationMs = normalized.DurationMs,
                Warnings = normalized.Warnings
            }, paths.RootPath, cancellationToken).ConfigureAwait(false);

            return CapabilityResult.Ok(new
            {
                projectId = project.Id,
                experimentId = experiment.Id,
                evaluation = normalized,
                experimentStatus = updatedExperiment.Status,
                warnings,
                message = "Evaluation recorded. Explain each metric, compare with the baseline and state whether the objective was met."
            }, warnings);
        }

        var finalFailure = failure ?? ProviderResolver.NormalizeFailure(null, "evaluation", AiErrorCodes.EvaluationFailed, $"Evaluation provider '{provider.Id}' failed.", project.Id, experiment.Id, trainingJobId);
        await runtime.Events.PublishAsync(new AiEvaluationFailedEvent
        {
            SourcePluginId = AiContainerSdkInfo.RootPluginId,
            ProjectId = project.Id,
            ExperimentId = experiment.Id,
            EvaluationId = evaluationId,
            ProviderId = provider.Id,
            Failure = finalFailure
        }, paths.RootPath, cancellationToken).ConfigureAwait(false);

        return CapabilityResult.Fail(
            $"Evaluation '{evaluationId}' failed: {finalFailure.Message} The result was recorded in experiment '{experiment.Id}'.",
            AiErrorCodes.EvaluationFailed) with { Warnings = warnings };
    }
}

internal sealed class BenchmarkRunCapability : AiCapabilityBase
{
    public override CapabilityDescriptor Describe() => new()
    {
        Id = CapabilityIds.BenchmarkRun,
        Name = "Run Model Benchmark",
        Description =
            "Invokes a registered benchmark provider (from a specialist sub-plugin) for an experiment and records benchmark scores in experiment history. " +
            "Emits ai.benchmark.started and ai.benchmark.completed or ai.benchmark.failed. No benchmark provider is bundled with the root container. " +
            "Explain what a benchmark measures, its limits and whether the comparison is fair before drawing conclusions.",
        Tags = ["ai", "benchmark", "evaluation", "provider", "experiment"],
        Categories = ["ai.development", "ai.development.fundamentals"],
        Inputs = ["benchmark-request"],
        Outputs = ["benchmark-result"],
        Skills = ["ai-evaluation-fundamentals"],
        InputSchema = Schema("""
        {
          "type": "object",
          "required": ["experimentId"],
          "properties": {
            "projectPath": { "type": "string", "default": "." },
            "experimentId": { "type": "string" },
            "providerId": { "type": "string", "description": "Benchmark provider id. Optional when exactly one provider matches the discipline." },
            "benchmarks": { "type": "array", "items": { "type": "string" }, "description": "Benchmark names or suites. Empty uses provider defaults." },
            "parameters": { "type": "object", "description": "Provider-specific benchmark parameters." },
            "trainingJobId": { "type": "string", "description": "Optional training job to associate with the benchmark." }
          }
        }
        """),
        Permissions = [AioPermission.FileSystemRead, AioPermission.FileSystemWrite]
    };

    protected override async Task<CapabilityResult> ExecuteCoreAsync(MlIntelligenceRuntime runtime, CapabilityInvocation invocation, CancellationToken cancellationToken)
    {
        var paths = runtime.Projects.ResolvePaths(invocation.GetStringArgument("projectPath"));
        var project = await runtime.Projects.LoadAsync(paths, cancellationToken).ConfigureAwait(false);
        var experimentId = RequireString(invocation, "experimentId");
        var experiment = await runtime.Experiments.LoadAsync(paths, experimentId, cancellationToken).ConfigureAwait(false);
        var disciplineId = experiment.DisciplineId ?? (string.IsNullOrWhiteSpace(project.DisciplineId) ? null : project.DisciplineId);
        var provider = ProviderResolver.Resolve(runtime.Extensions.GetAll<IAiBenchmarkProvider>(), OptionalString(invocation, "providerId"), disciplineId, "benchmark");
        var trainingJobId = OptionalString(invocation, "trainingJobId");
        if (trainingJobId is not null)
        {
            var job = await runtime.Jobs.GetAsync(paths, trainingJobId, cancellationToken).ConfigureAwait(false);
            if (!string.Equals(job.Definition.ExperimentId, experiment.Id, StringComparison.OrdinalIgnoreCase))
            {
                throw new AiCapabilityException(AiErrorCodes.InvalidArguments, $"Training job '{trainingJobId}' belongs to experiment '{job.Definition.ExperimentId}', not '{experiment.Id}'.");
            }
        }

        var allArtifacts = await runtime.Artifacts.ListAsync(paths, cancellationToken).ConfigureAwait(false);
        var artifacts = experiment.ArtifactIds
            .Select(id => allArtifacts.FirstOrDefault(item => string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase)))
            .Where(item => item is not null)
            .Select(item => item!)
            .ToList();

        var benchmarkId = AiIdentifiers.NewId("bench_");
        var startedAt = DateTimeOffset.UtcNow;
        var benchmarks = OptionalStringList(invocation, "benchmarks");
        var request = new AiBenchmarkRequest
        {
            ProjectId = project.Id,
            ProjectRootPath = paths.RootPath,
            ExperimentId = experiment.Id,
            Model = experiment.Model,
            Artifacts = artifacts,
            Datasets = experiment.Datasets,
            Benchmarks = benchmarks,
            Parameters = OptionalObjectMap(invocation, "parameters"),
            TrainingJobId = trainingJobId
        };

        await runtime.Events.PublishAsync(new AiBenchmarkStartedEvent
        {
            SourcePluginId = AiContainerSdkInfo.RootPluginId,
            ProjectId = project.Id,
            ExperimentId = experiment.Id,
            BenchmarkId = benchmarkId,
            ProviderId = provider.Id,
            Benchmarks = benchmarks
        }, paths.RootPath, cancellationToken).ConfigureAwait(false);

        AiBenchmarkResult normalized;
        AiFailure? failure = null;
        try
        {
            var raw = await provider.RunAsync(request, cancellationToken).ConfigureAwait(false);
            if (raw is null)
            {
                failure = ProviderResolver.BuildFailure("benchmark", AiErrorCodes.ProviderFailed, $"Benchmark provider '{provider.Id}' returned no result.", project.Id, experiment.Id, trainingJobId);
                normalized = new AiBenchmarkResult { Id = benchmarkId, ExperimentId = experiment.Id, ProviderId = provider.Id, Success = false, Failure = failure };
            }
            else
            {
                var completedAt = raw.CompletedAt ?? DateTimeOffset.UtcNow;
                normalized = raw with
                {
                    Id = benchmarkId,
                    ExperimentId = experiment.Id,
                    ProviderId = provider.Id,
                    StartedAt = raw.StartedAt == default ? startedAt : raw.StartedAt,
                    CompletedAt = completedAt,
                    DurationMs = raw.DurationMs ?? Math.Max(0, (long)(completedAt - (raw.StartedAt == default ? startedAt : raw.StartedAt)).TotalMilliseconds)
                };
                if (!normalized.Success)
                {
                    failure = ProviderResolver.NormalizeFailure(normalized.Failure, "benchmark", AiErrorCodes.BenchmarkFailed,
                        $"Benchmark provider '{provider.Id}' reported an unsuccessful benchmark.", project.Id, experiment.Id, trainingJobId);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (AiProviderException ex)
        {
            failure = ProviderResolver.BuildFailure("benchmark", ex.ErrorCode, $"Benchmark provider '{provider.Id}' failed: {ex.Message}", project.Id, experiment.Id, trainingJobId, ex.Retryable);
            normalized = new AiBenchmarkResult { Id = benchmarkId, ExperimentId = experiment.Id, ProviderId = provider.Id, Success = false, Failure = failure, StartedAt = startedAt, CompletedAt = DateTimeOffset.UtcNow };
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            failure = ProviderResolver.BuildFailure("benchmark", AiErrorCodes.BenchmarkFailed, $"Benchmark provider '{provider.Id}' failed: {ex.Message}", project.Id, experiment.Id, trainingJobId);
            normalized = new AiBenchmarkResult { Id = benchmarkId, ExperimentId = experiment.Id, ProviderId = provider.Id, Success = false, Failure = failure, StartedAt = startedAt, CompletedAt = DateTimeOffset.UtcNow };
        }

        var warnings = normalized.Warnings.ToList();
        if (normalized.DurationMs is null)
        {
            normalized = normalized with { DurationMs = Math.Max(0, (long)((normalized.CompletedAt ?? DateTimeOffset.UtcNow) - normalized.StartedAt).TotalMilliseconds) };
        }

        var artifactIds = new List<string>();
        foreach (var registration in normalized.Artifacts)
        {
            try
            {
                var artifact = await runtime.Artifacts.RegisterAsync(paths, project.Id, registration, experiment.Id, trainingJobId, cancellationToken).ConfigureAwait(false);
                artifactIds.Add(artifact.Id);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                warnings.Add($"Benchmark artifact '{registration.Path}' could not be registered: {ex.Message}");
            }
        }

        normalized = normalized with { Warnings = warnings };
        var updatedExperiment = await runtime.Experiments.UpdateAsync(paths, experiment.Id, existing => existing with
        {
            Benchmarks = existing.Benchmarks.Append(normalized).ToList(),
            ArtifactIds = existing.ArtifactIds.Concat(artifactIds).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            Warnings = existing.Warnings.Concat(warnings).Distinct(StringComparer.Ordinal).ToList(),
            Failure = normalized.Success ? existing.Failure : (failure ?? existing.Failure)
        }, cancellationToken).ConfigureAwait(false);

        if (normalized.Success)
        {
            await runtime.Events.PublishAsync(new AiBenchmarkCompletedEvent
            {
                SourcePluginId = AiContainerSdkInfo.RootPluginId,
                ProjectId = project.Id,
                ExperimentId = experiment.Id,
                BenchmarkId = benchmarkId,
                ProviderId = provider.Id,
                Scores = normalized.Scores,
                Summary = normalized.Summary,
                DurationMs = normalized.DurationMs,
                Warnings = normalized.Warnings
            }, paths.RootPath, cancellationToken).ConfigureAwait(false);

            return CapabilityResult.Ok(new
            {
                projectId = project.Id,
                experimentId = experiment.Id,
                benchmark = normalized,
                experimentStatus = updatedExperiment.Status,
                warnings,
                message = "Benchmark recorded. Explain what was measured, the conditions and the limitations before comparing."
            }, warnings);
        }

        var finalFailure = failure ?? ProviderResolver.NormalizeFailure(null, "benchmark", AiErrorCodes.BenchmarkFailed, $"Benchmark provider '{provider.Id}' failed.", project.Id, experiment.Id, trainingJobId);
        await runtime.Events.PublishAsync(new AiBenchmarkFailedEvent
        {
            SourcePluginId = AiContainerSdkInfo.RootPluginId,
            ProjectId = project.Id,
            ExperimentId = experiment.Id,
            BenchmarkId = benchmarkId,
            ProviderId = provider.Id,
            Failure = finalFailure
        }, paths.RootPath, cancellationToken).ConfigureAwait(false);

        return CapabilityResult.Fail(
            $"Benchmark '{benchmarkId}' failed: {finalFailure.Message} The result was recorded in experiment '{experiment.Id}'.",
            AiErrorCodes.BenchmarkFailed) with { Warnings = warnings };
    }
}

/// <summary>Shared provider resolution and failure construction for evaluation-style capabilities.</summary>
internal static class ProviderResolver
{
    public static T Resolve<T>(IReadOnlyList<T> providers, string? providerId, string? disciplineId, string role)
        where T : class, IAiExtension
    {
        if (!string.IsNullOrWhiteSpace(providerId))
        {
            var match = providers.FirstOrDefault(item => string.Equals(item.Id, providerId, StringComparison.OrdinalIgnoreCase));
            if (match is null)
            {
                throw new AiCapabilityException(
                    AiErrorCodes.ProviderNotFound,
                    $"No {role} provider with id '{providerId}' is registered. Registered {role} providers: {(providers.Count == 0 ? "none" : string.Join(", ", providers.Select(item => item.Id)))}. " +
                    $"Install a specialist sub-plugin that contributes a {role} provider.");
            }

            return match;
        }

        List<T> candidates = providers.Where(item => item switch
        {
            IAiEvaluationProvider evaluation => MlIntelligenceRuntime.MatchesDiscipline(evaluation.Disciplines, disciplineId),
            IAiBenchmarkProvider benchmark => MlIntelligenceRuntime.MatchesDiscipline(benchmark.Disciplines, disciplineId),
            _ => true
        }).ToList();

        if (candidates.Count == 1)
        {
            return candidates[0];
        }

        if (candidates.Count == 0)
        {
            throw new AiCapabilityException(
                AiErrorCodes.ProviderNotFound,
                $"No {role} provider is registered{(string.IsNullOrWhiteSpace(disciplineId) ? "" : $" for discipline '{disciplineId}'")}. " +
                $"Registered {role} providers: {(providers.Count == 0 ? "none" : string.Join(", ", providers.Select(item => item.Id)))}. " +
                $"Install and activate a specialist sub-plugin before running {role}s.");
        }

        throw new AiCapabilityException(
            AiErrorCodes.ProviderAmbiguous,
            $"Multiple {role} providers match: {string.Join(", ", candidates.Select(item => item.Id))}. Specify 'providerId' explicitly.");
    }

    public static AiFailure BuildFailure(
        string stage,
        string errorCode,
        string message,
        string projectId,
        string experimentId,
        string? trainingJobId,
        bool retryable = false) => new()
    {
        Stage = stage,
        Category = AiFailureCategories.Provider,
        Message = message,
        ErrorCode = errorCode,
        ProjectId = projectId,
        ExperimentId = experimentId,
        TrainingJobId = trainingJobId,
        Retryable = retryable,
        SuggestedActions =
        [
            $"Inspect the {stage} provider configuration, inputs and logs.",
            "Verify that required artifacts and datasets are registered and readable before retrying.",
            "If the failure persists, explain the limitation to the user and consider another registered provider."
        ]
    };

    public static AiFailure NormalizeFailure(
        AiFailure? failure,
        string stage,
        string fallbackCode,
        string fallbackMessage,
        string projectId,
        string experimentId,
        string? trainingJobId) => failure is null
        ? BuildFailure(stage, fallbackCode, fallbackMessage, projectId, experimentId, trainingJobId)
        : failure with
        {
            ProjectId = failure.ProjectId ?? projectId,
            ExperimentId = failure.ExperimentId ?? experimentId,
            TrainingJobId = failure.TrainingJobId ?? trainingJobId,
            ErrorCode = failure.ErrorCode ?? fallbackCode,
            SuggestedActions = failure.SuggestedActions.Count > 0
                ? failure.SuggestedActions
                : [$"Inspect the {stage} failure details and provider logs."]
        };
}
