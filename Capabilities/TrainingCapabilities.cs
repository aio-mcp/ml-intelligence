using System.Text.Json;
using System.Globalization;
using System.Text.Json.Nodes;
using AIO.Sdk.Capabilities;
using AioMcp.MlIntelligence.Sdk.Models;
using AioMcp.Plugins.MlIntelligence.Runtime;

namespace AioMcp.Plugins.MlIntelligence.Capabilities;

internal sealed class TrainingSubmitCapability : AiCapabilityBase
{
    public override CapabilityDescriptor Describe() => new()
    {
        Id = CapabilityIds.TrainingSubmit,
        Name = "Submit Background Training Job",
        Description =
            "Validates a training configuration with the selected training executor, then submits it as a background job and returns immediately with a job id. " +
            "The job runs with a lifetime independent of this request; progress, telemetry and completion are delivered through ai.training.status, ai.training.telemetry and the core event bus. " +
            "No training executor is bundled with the root container: install a specialist sub-plugin whose trainer implements the SDK executor contract.",
        Tags = ["ai", "training", "background", "job", "submit", "async", "telemetry"],
        Categories = ["ai.development", "ai.development.fundamentals"],
        Inputs = ["training-job-request"],
        Outputs = ["training-job"],
        Skills = ["ai-training-fundamentals", "ai-hardware-and-resources"],
        InputSchema = Schema("""
        {
          "type": "object",
          "required": ["experimentId"],
          "properties": {
            "projectPath": { "type": "string", "default": "." },
            "experimentId": { "type": "string", "description": "Experiment the job trains." },
            "executorId": { "type": "string", "description": "Training executor id. Optional when exactly one registered executor supports the discipline." },
            "hyperparameters": { "type": "object", "description": "Overrides merged over the experiment hyperparameters." },
            "configuration": { "type": "object", "description": "Executor-specific configuration merged over the experiment configuration." },
            "resources": { "type": "object", "description": "Compute requirements: cpuCores, memoryBytes, gpuCount, gpuMemoryBytes, diskBytes, acceleratorBackends, notes." },
            "seeds": { "type": "array", "items": { "type": "integer" }, "description": "Random seeds. Defaults to the experiment seeds." },
            "tags": { "type": "array", "items": { "type": "string" } }
          }
        }
        """),
        Permissions = [AioPermission.FileSystemRead, AioPermission.FileSystemWrite],
        ResourceRequirements = new JsonObject { ["backgroundJob"] = true, ["blocking"] = false }
    };

    protected override async Task<CapabilityResult> ExecuteCoreAsync(MlIntelligenceRuntime runtime, CapabilityInvocation invocation, CancellationToken cancellationToken)
    {
        var paths = runtime.Projects.ResolvePaths(invocation.GetStringArgument("projectPath"));
        var project = await runtime.Projects.LoadAsync(paths, cancellationToken).ConfigureAwait(false);
        var experimentId = RequireString(invocation, "experimentId");
        var experiment = await runtime.Experiments.LoadAsync(paths, experimentId, cancellationToken).ConfigureAwait(false);
        var disciplineId = experiment.DisciplineId ?? (string.IsNullOrWhiteSpace(project.DisciplineId) ? null : project.DisciplineId);

        var (executor, errorCode, error) = runtime.ResolveExecutor(OptionalString(invocation, "executorId"), disciplineId);
        if (executor is null)
        {
            throw new AiCapabilityException(errorCode ?? AiErrorCodes.ExecutorNotFound, error ?? "No training executor could be resolved.");
        }

        var hyperparameters = MergeOverrides(experiment.Hyperparameters, OptionalObjectMap(invocation, "hyperparameters"));
        var configuration = MergeOverrides(experiment.Configuration, OptionalObjectMap(invocation, "configuration"));
        var seedsProvided = invocation.TryGetArgument("seeds", out _);
        var seeds = seedsProvided ? OptionalIntList(invocation, "seeds") : experiment.Seeds;
        var tagsProvided = invocation.TryGetArgument("tags", out _);
        var tags = tagsProvided ? OptionalStringList(invocation, "tags") : experiment.Tags;
        var resources = OptionalObject<AiResourceRequirements>(invocation, "resources");
        var jobId = AiIdentifiers.NewId("job_");
        var definition = new AiTrainingJobDefinition
        {
            Id = jobId,
            ProjectId = project.Id,
            ExperimentId = experiment.Id,
            ExecutorId = executor.Id,
            FrameworkId = experiment.FrameworkId ?? project.FrameworkId,
            Hyperparameters = hyperparameters,
            Configuration = configuration,
            Resources = resources,
            Seeds = seeds.ToList(),
            Tags = tags.ToList(),
            OutputDirectory = $".aio-ai/runs/{jobId}",
            CreatedAt = DateTimeOffset.UtcNow
        };

        AiTrainingValidationResult validation;
        try
        {
            validation = executor.Validate(new AiTrainingJobValidationContext
            {
                Job = definition,
                Project = project,
                Experiment = experiment,
                ProjectRootPath = paths.RootPath
            }) ?? new AiTrainingValidationResult();
        }
        catch (AiProviderException ex)
        {
            throw new AiCapabilityException(ex.ErrorCode, $"Training executor '{executor.Id}' failed validation: {ex.Message}");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            throw new AiCapabilityException(AiErrorCodes.ProviderFailed, $"Training executor '{executor.Id}' failed validation: {ex.Message}");
        }

        if (!validation.IsValid)
        {
            var message = $"Training configuration was rejected by executor '{executor.Id}': {string.Join(" ", validation.Errors)}";
            throw new AiCapabilityException(AiErrorCodes.ValidationFailed, message, validation.Warnings);
        }

        var hardware = await runtime.LocalHardware.DiscoverAsync(new AiResourceDiscoveryRequest { ProjectRootPath = paths.RootPath }, cancellationToken).ConfigureAwait(false);
        var snapshot = await runtime.Jobs.SubmitAsync(paths, project, experiment, definition, executor, hardware, cancellationToken).ConfigureAwait(false);

        var warnings = validation.Warnings.ToList();
        return CapabilityResult.Ok(new
        {
            jobId = snapshot.Definition.Id,
            status = snapshot.State,
            job = snapshot,
            executorId = executor.Id,
            frameworkId = snapshot.Definition.FrameworkId,
            message = $"Training job '{snapshot.Definition.Id}' was accepted and started in the background. The current interaction can continue.",
            warnings,
            guidance = new[]
            {
                "Explain any validation warnings to the user and confirm the job is running in the background.",
                "Inspect state with ai.training.status and samples with ai.training.telemetry; no need to block on completion.",
                "Pause, resume or cancel with ai.training.control. Pause/resume are only available if supportsPause/supportsResume are true."
            }
        }, warnings);
    }

    private static IReadOnlyDictionary<string, JsonElement> MergeOverrides(
        IReadOnlyDictionary<string, JsonElement> baseline,
        IReadOnlyDictionary<string, JsonElement> overrides)
    {
        var merged = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var pair in baseline)
        {
            merged[pair.Key] = pair.Value;
        }

        foreach (var pair in overrides)
        {
            merged[pair.Key] = pair.Value;
        }

        return merged;
    }
}

internal sealed class TrainingStatusCapability : AiCapabilityBase
{
    public override CapabilityDescriptor Describe() => new()
    {
        Id = CapabilityIds.TrainingStatus,
        Name = "Get Training Job Status",
        Description =
            "Returns a training job's state, progress, latest telemetry sample, warnings, structured failure and final result, plus pause/resume support. " +
            "Jobs persisted by a previous host process that are no longer active are reported as interrupted rather than misleadingly running.",
        Tags = ["ai", "training", "job", "status", "background", "telemetry"],
        Categories = ["ai.development", "ai.development.fundamentals"],
        Inputs = ["training-job-id"],
        Outputs = ["training-job"],
        Skills = ["ai-training-fundamentals"],
        InputSchema = Schema("""
        {
          "type": "object",
          "required": ["jobId"],
          "properties": {
            "projectPath": { "type": "string", "default": "." },
            "jobId": { "type": "string" }
          }
        }
        """),
        Permissions = [AioPermission.FileSystemRead]
    };

    protected override async Task<CapabilityResult> ExecuteCoreAsync(MlIntelligenceRuntime runtime, CapabilityInvocation invocation, CancellationToken cancellationToken)
    {
        var paths = runtime.Projects.ResolvePaths(invocation.GetStringArgument("projectPath"));
        var project = await runtime.Projects.LoadAsync(paths, cancellationToken).ConfigureAwait(false);
        var jobId = RequireString(invocation, "jobId");
        var snapshot = await runtime.Jobs.GetAsync(paths, jobId, cancellationToken).ConfigureAwait(false);
        var terminal = AiJobStates.IsTerminal(snapshot.State);
        IReadOnlyList<string> guidance = terminal
            ? snapshot.State switch
            {
                AiJobStates.Succeeded => new[] { "Explain the final metrics and interpret them against the objective. Registered artifacts are listed in artifactIds; evaluate with ai.evaluation.run." },
                AiJobStates.Failed => new[] { "Read failure.message, failure.diagnostics and failure.suggestedActions before retrying. Explain the failure to the user." },
                AiJobStates.Interrupted => new[] { "The job is no longer running because the host stopped. Inspect persisted telemetry and checkpoints, then submit a new job if needed." },
                _ => new[] { "The job was cancelled. Its artifacts and telemetry remain available; submit a new job to rerun the experiment." }
            }
            : new[] { "The job is still running in the background. Continue the conversation or inspect it again later with ai.training.status." };

        return CapabilityResult.Ok(new
        {
            projectId = project.Id,
            jobId = snapshot.Definition.Id,
            status = snapshot.State,
            terminal,
            job = snapshot
        }, BuildWarnings(snapshot));
    }

    private static IReadOnlyList<string> BuildWarnings(AiTrainingJobSnapshot snapshot)
    {
        var warnings = new List<string>();
        if (snapshot.State == AiJobStates.Paused && !snapshot.SupportsResume)
        {
            warnings.Add("The job is paused but the executor reports that resume is not supported.");
        }

        return warnings;
    }
}

internal sealed class TrainingTelemetryCapability : AiCapabilityBase
{
    public override CapabilityDescriptor Describe() => new()
    {
        Id = CapabilityIds.TrainingTelemetry,
        Name = "Get Training Telemetry",
        Description =
            "Returns recorded training telemetry samples for a job in chronological order (most recent samples when limited): epoch, step, training/validation loss, " +
            "learning rate, batch size, throughput, duration, estimated remaining time, resource utilisation and extra numeric metrics. " +
            "An optional ISO-8601 'after' timestamp returns only samples recorded after that time.",
        Tags = ["ai", "training", "telemetry", "metrics", "job", "observe"],
        Categories = ["ai.development", "ai.development.fundamentals"],
        Inputs = ["training-job-id"],
        Outputs = ["training-telemetry"],
        Skills = ["ai-training-fundamentals", "ai-guided-development"],
        InputSchema = Schema("""
        {
          "type": "object",
          "required": ["jobId"],
          "properties": {
            "projectPath": { "type": "string", "default": "." },
            "jobId": { "type": "string" },
            "limit": { "type": "integer", "default": 50, "minimum": 1, "maximum": 500, "description": "Maximum number of most recent samples." },
            "after": { "type": "string", "description": "Optional ISO-8601 timestamp; only samples after it are returned." }
          }
        }
        """),
        Permissions = [AioPermission.FileSystemRead]
    };

    protected override async Task<CapabilityResult> ExecuteCoreAsync(MlIntelligenceRuntime runtime, CapabilityInvocation invocation, CancellationToken cancellationToken)
    {
        var paths = runtime.Projects.ResolvePaths(invocation.GetStringArgument("projectPath"));
        await runtime.Projects.LoadAsync(paths, cancellationToken).ConfigureAwait(false);
        var jobId = RequireString(invocation, "jobId");
        var limit = Math.Clamp(OptionalInt(invocation, "limit") ?? 50, 1, 500);
        DateTimeOffset? after = null;
        var afterRaw = OptionalString(invocation, "after");
        if (afterRaw is not null)
        {
            if (!DateTimeOffset.TryParse(afterRaw, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed))
            {
                throw new AiCapabilityException(AiErrorCodes.InvalidArguments, "Argument 'after' must be an ISO-8601 timestamp.");
            }

            after = parsed;
        }

        var telemetry = await runtime.Jobs.LoadTelemetryAsync(paths, jobId, limit, after, cancellationToken).ConfigureAwait(false);
        var snapshot = await runtime.Jobs.GetAsync(paths, jobId, cancellationToken).ConfigureAwait(false);
        return CapabilityResult.Ok(new
        {
            jobId,
            status = snapshot.State,
            count = telemetry.Count,
            telemetry,
            latest = snapshot.LatestTelemetry,
            guidance = new[]
            {
                "Interpret the trend, not a single point: explain what decreasing training loss, diverging validation loss or plateaus mean for the user.",
                "If loss is not decreasing or diverges, suggest concrete causes and next experiments rather than simply restarting."
            }
        });
    }
}

internal sealed class TrainingControlCapability : AiCapabilityBase
{
    public override CapabilityDescriptor Describe() => new()
    {
        Id = CapabilityIds.TrainingControl,
        Name = "Control Training Job",
        Description =
            "Requests pause, resume or cancel for an active background training job. Pause and resume are only available when the executor reports support; " +
            "otherwise a structured pause_not_supported / resume_not_supported error is returned. Cancellation changes the job state immediately and notifies the executor.",
        Tags = ["ai", "training", "job", "pause", "resume", "cancel"],
        Categories = ["ai.development", "ai.development.fundamentals"],
        Inputs = ["training-job-control"],
        Outputs = ["training-job"],
        Skills = ["ai-training-fundamentals"],
        InputSchema = Schema("""
        {
          "type": "object",
          "required": ["jobId", "action"],
          "properties": {
            "projectPath": { "type": "string", "default": "." },
            "jobId": { "type": "string" },
            "action": { "type": "string", "enum": ["pause", "resume", "cancel"] }
          }
        }
        """),
        Permissions = [AioPermission.FileSystemRead, AioPermission.FileSystemWrite]
    };

    protected override async Task<CapabilityResult> ExecuteCoreAsync(MlIntelligenceRuntime runtime, CapabilityInvocation invocation, CancellationToken cancellationToken)
    {
        var paths = runtime.Projects.ResolvePaths(invocation.GetStringArgument("projectPath"));
        await runtime.Projects.LoadAsync(paths, cancellationToken).ConfigureAwait(false);
        var jobId = RequireString(invocation, "jobId");
        var action = RequireString(invocation, "action").ToLowerInvariant();
        if (action is not ("pause" or "resume" or "cancel"))
        {
            throw new AiCapabilityException(AiErrorCodes.InvalidArguments, "Argument 'action' must be one of: pause, resume, cancel.");
        }

        var snapshot = await runtime.Jobs.ControlAsync(paths, jobId, action, cancellationToken).ConfigureAwait(false);
        var terminal = AiJobStates.IsTerminal(snapshot.State);
        var message = action switch
        {
            "pause" => $"Pause requested for job '{jobId}'. Current state: {snapshot.State}.",
            "resume" => $"Resume requested for job '{jobId}'. Current state: {snapshot.State}.",
            _ => $"Cancel requested for job '{jobId}'. Current state: {snapshot.State}."
        };

        return CapabilityResult.Ok(new
        {
            jobId,
            action,
            status = snapshot.State,
            terminal,
            job = snapshot,
            message,
            guidance = terminal
                ? new[] { "The job has reached a terminal state. Inspect warnings and result." }
                : new[] { "Poll ai.training.status until the job reaches a terminal state." }
        });
    }
}

internal sealed class TrainingListCapability : AiCapabilityBase
{
    public override CapabilityDescriptor Describe() => new()
    {
        Id = CapabilityIds.TrainingList,
        Name = "List Training Jobs",
        Description = "Lists training job snapshots in an AI project, optionally filtered by experiment or state, newest first.",
        Tags = ["ai", "training", "job", "list"],
        Categories = ["ai.development", "ai.development.fundamentals"],
        Inputs = ["project-path"],
        Outputs = ["training-job-list"],
        InputSchema = Schema("""
        {
          "type": "object",
          "properties": {
            "projectPath": { "type": "string", "default": "." },
            "experimentId": { "type": "string" },
            "state": { "type": "string", "enum": ["queued", "running", "paused", "cancelling", "cancelled", "succeeded", "failed", "interrupted"] },
            "limit": { "type": "integer", "default": 50, "minimum": 1, "maximum": 200 }
          }
        }
        """),
        Permissions = [AioPermission.FileSystemRead]
    };

    protected override async Task<CapabilityResult> ExecuteCoreAsync(MlIntelligenceRuntime runtime, CapabilityInvocation invocation, CancellationToken cancellationToken)
    {
        var paths = runtime.Projects.ResolvePaths(invocation.GetStringArgument("projectPath"));
        var project = await runtime.Projects.LoadAsync(paths, cancellationToken).ConfigureAwait(false);
        var experimentId = OptionalString(invocation, "experimentId");
        var state = OptionalString(invocation, "state");
        if (state is not null)
        {
            state = RequireOneOf(state, AiJobStates.All, "state");
        }

        var limit = Math.Clamp(OptionalInt(invocation, "limit") ?? 50, 1, 200);
        var jobs = await runtime.Jobs.ListAsync(paths, experimentId, state, limit, cancellationToken).ConfigureAwait(false);
        return CapabilityResult.Ok(new
        {
            projectId = project.Id,
            jobs = jobs.Select(job => new
            {
                jobId = job.Definition.Id,
                experimentId = job.Definition.ExperimentId,
                executorId = job.Definition.ExecutorId,
                frameworkId = job.Definition.FrameworkId,
                state = job.State,
                terminal = AiJobStates.IsTerminal(job.State),
                queuedAt = job.QueuedAt,
                startedAt = job.StartedAt,
                completedAt = job.CompletedAt,
                durationMs = job.DurationMs,
                progressPercent = job.Progress?.Percent,
                failure = job.Failure
            }).ToList(),
            count = jobs.Count
        });
    }
}
