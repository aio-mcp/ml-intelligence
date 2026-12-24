using AioMcp.MlIntelligence.Sdk;
using System.Text.Json;
using System.Text.Json.Nodes;
using AioMcp.MlIntelligence.Sdk.Abstractions;
using AioMcp.MlIntelligence.Sdk.Eventing;
using AioMcp.MlIntelligence.Sdk.Extensibility;
using AioMcp.MlIntelligence.Sdk.Models;

namespace AioMcp.Plugins.MlIntelligence.Runtime;

/// <summary>
/// Owns the lifetime of background training jobs. Jobs run on the thread pool with their own
/// cancellation source linked only to container shutdown, never to the chat or MCP request that
/// submitted them. State transitions, telemetry and artifacts are persisted under
/// <c>.aio-ai/runs/{jobId}/</c>, and every transition is published on the core event bus.
/// </summary>
internal sealed class TrainingJobManager : IAsyncDisposable
{
    private const string JobType = "training";

    private readonly IAiExtensionRegistry _registry;
    private readonly AiEventPublisher _events;
    private readonly ExperimentStore _experiments;
    private readonly ArtifactStore _artifacts;
    private readonly IPluginLogger _logger;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly object _gate = new();
    private readonly Dictionary<string, JobRuntime> _active = new(StringComparer.OrdinalIgnoreCase);
    private readonly KeyedLock _jobLocks = new();
    private int _disposed;

    public TrainingJobManager(
        IAiExtensionRegistry registry,
        AiEventPublisher events,
        ExperimentStore experiments,
        ArtifactStore artifacts,
        IPluginLogger logger)
    {
        _registry = registry;
        _events = events;
        _experiments = experiments;
        _artifacts = artifacts;
        _logger = logger;
    }

    /// <summary>Registers a validated job, persists it and starts it in the background.</summary>
    public async Task<AiTrainingJobSnapshot> SubmitAsync(
        AiProjectPaths paths,
        AiProject project,
        AiExperimentRecord experiment,
        AiTrainingJobDefinition definition,
        IAiTrainingJobExecutor executor,
        AiResourceSnapshot? hardware,
        CancellationToken cancellationToken)
    {
        var workingDirectory = paths.RunDirectory(definition.Id);
        var normalized = definition with
        {
            ExecutorId = executor.Id,
            OutputDirectory = paths.ToRelative(workingDirectory)
        };

        var runtime = new JobRuntime
        {
            Paths = paths,
            Project = project,
            Experiment = experiment,
            Definition = normalized,
            Executor = executor,
            ProjectRootPath = paths.RootPath,
            WorkingDirectory = workingDirectory,
            Snapshot = new AiTrainingJobSnapshot
            {
                Definition = normalized,
                State = AiJobStates.Queued,
                QueuedAt = DateTimeOffset.UtcNow,
                Hardware = hardware
            }
        };
        runtime.Cancellation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);

        lock (_gate)
        {
            if (_disposed != 0)
            {
                throw new AiCapabilityException(AiErrorCodes.TrainingFailed, "The AI container is shutting down and cannot accept new training jobs.");
            }

            _active[normalized.Id] = runtime;
        }

        Directory.CreateDirectory(workingDirectory);
        await PersistAsync(runtime, cancellationToken).ConfigureAwait(false);

        try
        {
            await _experiments.UpdateAsync(paths, experiment.Id, existing => existing with
            {
                TrainingJobIds = existing.TrainingJobIds.Contains(normalized.Id, StringComparer.OrdinalIgnoreCase)
                    ? existing.TrainingJobIds
                    : existing.TrainingJobIds.Append(normalized.Id).ToList(),
                Status = AiExperimentStatuses.Training
            }, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            lock (_gate)
            {
                _active.Remove(normalized.Id);
            }

            throw;
        }

        await _events.PublishSafeAsync(new AiBackgroundJobSubmittedEvent
        {
            SourcePluginId = AiContainerSdkInfo.RootPluginId,
            ProjectId = project.Id,
            ExperimentId = experiment.Id,
            TrainingJobId = normalized.Id,
            JobType = JobType,
            ExecutorId = executor.Id,
            Definition = normalized
        }, paths.RootPath).ConfigureAwait(false);

        // Intentionally not awaited and not linked to the caller's cancellation token: the job
        // outlives the MCP request that submitted it.
        runtime.Runner = Task.Run(() => RunJobAsync(runtime), CancellationToken.None);

        return SnapshotOf(runtime);
    }

    /// <summary>Returns the current snapshot of a job, whether active in memory or persisted on disk.</summary>
    public async Task<AiTrainingJobSnapshot> GetAsync(AiProjectPaths paths, string jobId, CancellationToken cancellationToken)
    {
        AiIdentifiers.RequireSafeId(jobId, "jobId");
        lock (_gate)
        {
            if (_active.TryGetValue(jobId, out var active))
            {
                return SnapshotOf(active);
            }
        }

        return await LoadPersistedAsync(paths, jobId, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Lists job snapshots for a project, optionally filtered by experiment or state.</summary>
    public async Task<IReadOnlyList<AiTrainingJobSnapshot>> ListAsync(
        AiProjectPaths paths,
        string? experimentId,
        string? state,
        int limit,
        CancellationToken cancellationToken)
    {
        if (!Directory.Exists(paths.RunsDirectory))
        {
            return [];
        }

        var snapshots = new List<AiTrainingJobSnapshot>();
        foreach (var directory in Directory.EnumerateDirectories(paths.RunsDirectory))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var jobId = Path.GetFileName(directory);
            if (!AiIdentifiers.IsSafeId(jobId))
            {
                continue;
            }

            try
            {
                var snapshot = await GetAsync(paths, jobId, cancellationToken).ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(experimentId) &&
                    !string.Equals(snapshot.Definition.ExperimentId, experimentId, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(state) &&
                    !string.Equals(snapshot.State, state, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                snapshots.Add(snapshot);
            }
            catch (AiCapabilityException)
            {
                // Skip unreadable job directories rather than failing the listing.
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                // Skip unreadable job directories rather than failing the listing.
            }
        }

        return snapshots
            .OrderByDescending(item => item.QueuedAt)
            .Take(Math.Clamp(limit, 1, 200))
            .ToList();
    }

    /// <summary>Reads telemetry samples from the job's JSONL file, most recent <paramref name="limit"/> samples in order.</summary>
    public async Task<IReadOnlyList<AiTrainingTelemetry>> LoadTelemetryAsync(
        AiProjectPaths paths,
        string jobId,
        int limit,
        DateTimeOffset? after,
        CancellationToken cancellationToken)
    {
        AiIdentifiers.RequireSafeId(jobId, "jobId");
        var snapshot = await GetAsync(paths, jobId, cancellationToken).ConfigureAwait(false);
        _ = snapshot;
        var file = paths.TelemetryFile(jobId);
        if (!File.Exists(file))
        {
            return [];
        }

        var samples = new List<AiTrainingTelemetry>();
        foreach (var line in await File.ReadAllLinesAsync(file, cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            try
            {
                var sample = JsonSerializer.Deserialize<AiTrainingTelemetry>(line, AioJson.Options);
                if (sample is not null && (after is null || sample.Timestamp > after.Value))
                {
                    samples.Add(sample);
                }
            }
            catch (JsonException)
            {
                // Ignore a malformed trailing line.
            }
        }

        return samples.Count <= limit ? samples : samples.Skip(samples.Count - Math.Clamp(limit, 1, 500)).ToList();
    }

    /// <summary>Pauses, resumes or cancels a job. Returns the resulting snapshot.</summary>
    public async Task<AiTrainingJobSnapshot> ControlAsync(
        AiProjectPaths paths,
        string jobId,
        string action,
        CancellationToken cancellationToken)
    {
        AiIdentifiers.RequireSafeId(jobId, "jobId");
        var normalizedAction = action.Trim().ToLowerInvariant();

        JobRuntime? runtime;
        lock (_gate)
        {
            _active.TryGetValue(jobId, out runtime);
        }

        if (runtime is null)
        {
            var persisted = await LoadPersistedAsync(paths, jobId, cancellationToken).ConfigureAwait(false);
            throw new AiCapabilityException(
                AiErrorCodes.JobNotActive,
                $"Job '{jobId}' is not active (state: {persisted.State}). Only active jobs can be paused, resumed or cancelled.");
        }

        switch (normalizedAction)
        {
            case "cancel":
                return await CancelAsync(runtime, cancellationToken).ConfigureAwait(false);
            case "pause":
                return await PauseAsync(runtime, cancellationToken).ConfigureAwait(false);
            case "resume":
                return await ResumeAsync(runtime, cancellationToken).ConfigureAwait(false);
            default:
                throw new AiCapabilityException(
                    AiErrorCodes.InvalidArguments,
                    $"Argument 'action' must be one of 'pause', 'resume' or 'cancel'; received '{action}'.");
        }
    }

    private async Task<AiTrainingJobSnapshot> CancelAsync(JobRuntime runtime, CancellationToken cancellationToken)
    {
        string state;
        string previousState;
        IAiTrainingJobRun? run;
        lock (runtime.Sync)
        {
            state = runtime.Snapshot.State;
            if (AiJobStates.IsTerminal(state))
            {
                throw new AiCapabilityException(
                    AiErrorCodes.JobNotActive,
                    $"Job '{runtime.Definition.Id}' has already finished with state '{state}' and cannot be cancelled.");
            }

            previousState = state;
            runtime.CancelRequested = true;
            run = runtime.Run;
            if (state is AiJobStates.Queued or AiJobStates.Running or AiJobStates.Paused)
            {
                runtime.Snapshot = runtime.Snapshot with
                {
                    State = AiJobStates.Cancelling,
                    Progress = runtime.Snapshot.Progress
                };
                state = AiJobStates.Cancelling;
            }
        }

        if (!string.Equals(previousState, AiJobStates.Cancelling, StringComparison.OrdinalIgnoreCase))
        {
            await PersistAsync(runtime, CancellationToken.None).ConfigureAwait(false);
            await _events.PublishSafeAsync(new AiBackgroundJobStatusChangedEvent
            {
                SourcePluginId = AiContainerSdkInfo.RootPluginId,
                ProjectId = runtime.Definition.ProjectId,
                ExperimentId = runtime.Definition.ExperimentId,
                TrainingJobId = runtime.Definition.Id,
                JobType = JobType,
                PreviousState = previousState,
                State = AiJobStates.Cancelling,
                Message = "Cancellation requested."
            }, runtime.ProjectRootPath).ConfigureAwait(false);
        }

        try
        {
            runtime.Cancellation.Cancel();
        }
        catch (AggregateException ex)
        {
            _logger.Warn($"Cancellation callbacks threw for job '{runtime.Definition.Id}': {ex.Message}");
        }

        if (run is not null)
        {
            try
            {
                await run.CancelAsync(CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                _logger.Warn($"Training executor '{runtime.Definition.ExecutorId}' threw while cancelling job '{runtime.Definition.Id}': {ex.Message}");
            }
        }

        var runner = runtime.Runner;
        if (runner is not null)
        {
            using var grace = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            grace.CancelAfter(TimeSpan.FromSeconds(2));
            try
            {
                await Task.WhenAny(runner, Task.Delay(Timeout.InfiniteTimeSpan, grace.Token)).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // The caller cancelled the wait or the grace period elapsed; the job continues winding down.
            }
        }

        return SnapshotOf(runtime);
    }

    private async Task<AiTrainingJobSnapshot> PauseAsync(JobRuntime runtime, CancellationToken cancellationToken)
    {
        IAiTrainingJobRun run;
        string executorId;
        lock (runtime.Sync)
        {
            var state = runtime.Snapshot.State;
            if (AiJobStates.IsTerminal(state))
            {
                throw new AiCapabilityException(
                    AiErrorCodes.JobNotActive,
                    $"Job '{runtime.Definition.Id}' has already finished with state '{state}'.");
            }

            if (!string.Equals(state, AiJobStates.Running, StringComparison.OrdinalIgnoreCase) || runtime.Run is null)
            {
                throw new AiCapabilityException(
                    AiErrorCodes.JobNotActive,
                    $"Job '{runtime.Definition.Id}' is in state '{state}' and cannot be paused. Only running jobs can be paused.");
            }

            if (!runtime.Run.SupportsPause)
            {
                throw new AiCapabilityException(
                    AiErrorCodes.PauseNotSupported,
                    $"Training executor '{runtime.Executor.Id}' does not support pausing jobs. Use ai.training.control action=cancel to stop the job, or let it finish.");
            }

            run = runtime.Run;
            executorId = runtime.Executor.Id;
        }

        await run.PauseAsync(cancellationToken).ConfigureAwait(false);

        bool changed;
        lock (runtime.Sync)
        {
            changed = string.Equals(runtime.Snapshot.State, AiJobStates.Running, StringComparison.OrdinalIgnoreCase);
            if (changed)
            {
                runtime.Snapshot = runtime.Snapshot with { State = AiJobStates.Paused };
            }
        }

        if (changed)
        {
            await PersistAsync(runtime, CancellationToken.None).ConfigureAwait(false);
            await _events.PublishSafeAsync(new AiBackgroundJobStatusChangedEvent
            {
                SourcePluginId = AiContainerSdkInfo.RootPluginId,
                ProjectId = runtime.Definition.ProjectId,
                ExperimentId = runtime.Definition.ExperimentId,
                TrainingJobId = runtime.Definition.Id,
                JobType = JobType,
                PreviousState = AiJobStates.Running,
                State = AiJobStates.Paused,
                Message = $"Paused by executor '{executorId}'."
            }, runtime.ProjectRootPath).ConfigureAwait(false);
            await _events.PublishSafeAsync(new AiTrainingPausedEvent
            {
                SourcePluginId = AiContainerSdkInfo.RootPluginId,
                ProjectId = runtime.Definition.ProjectId,
                ExperimentId = runtime.Definition.ExperimentId,
                TrainingJobId = runtime.Definition.Id
            }, runtime.ProjectRootPath).ConfigureAwait(false);
        }

        return SnapshotOf(runtime);
    }

    private async Task<AiTrainingJobSnapshot> ResumeAsync(JobRuntime runtime, CancellationToken cancellationToken)
    {
        IAiTrainingJobRun run;
        lock (runtime.Sync)
        {
            var state = runtime.Snapshot.State;
            if (AiJobStates.IsTerminal(state))
            {
                throw new AiCapabilityException(
                    AiErrorCodes.JobNotActive,
                    $"Job '{runtime.Definition.Id}' has already finished with state '{state}'.");
            }

            if (!string.Equals(state, AiJobStates.Paused, StringComparison.OrdinalIgnoreCase))
            {
                throw new AiCapabilityException(
                    AiErrorCodes.JobNotPaused,
                    $"Job '{runtime.Definition.Id}' is not paused (state: '{state}').");
            }

            if (runtime.Run is null || !runtime.Run.SupportsResume)
            {
                throw new AiCapabilityException(
                    AiErrorCodes.ResumeNotSupported,
                    $"Training executor '{runtime.Executor.Id}' does not support resuming jobs.");
            }

            run = runtime.Run;
        }

        await run.ResumeAsync(cancellationToken).ConfigureAwait(false);

        bool changed;
        lock (runtime.Sync)
        {
            changed = string.Equals(runtime.Snapshot.State, AiJobStates.Paused, StringComparison.OrdinalIgnoreCase);
            if (changed)
            {
                runtime.Snapshot = runtime.Snapshot with { State = AiJobStates.Running };
            }
        }

        if (changed)
        {
            await PersistAsync(runtime, CancellationToken.None).ConfigureAwait(false);
            await _events.PublishSafeAsync(new AiBackgroundJobStatusChangedEvent
            {
                SourcePluginId = AiContainerSdkInfo.RootPluginId,
                ProjectId = runtime.Definition.ProjectId,
                ExperimentId = runtime.Definition.ExperimentId,
                TrainingJobId = runtime.Definition.Id,
                JobType = JobType,
                PreviousState = AiJobStates.Paused,
                State = AiJobStates.Running,
                Message = "Resumed."
            }, runtime.ProjectRootPath).ConfigureAwait(false);
            await _events.PublishSafeAsync(new AiTrainingResumedEvent
            {
                SourcePluginId = AiContainerSdkInfo.RootPluginId,
                ProjectId = runtime.Definition.ProjectId,
                ExperimentId = runtime.Definition.ExperimentId,
                TrainingJobId = runtime.Definition.Id
            }, runtime.ProjectRootPath).ConfigureAwait(false);
        }

        return SnapshotOf(runtime);
    }

    private async Task RunJobAsync(JobRuntime runtime)
    {
        var jobToken = runtime.Cancellation.Token;
        try
        {
            if (jobToken.IsCancellationRequested)
            {
                await FinalizeCancelledAsync(runtime, "Cancelled before training started.").ConfigureAwait(false);
                return;
            }

            var startedAt = DateTimeOffset.UtcNow;
            lock (runtime.Sync)
            {
                runtime.Snapshot = runtime.Snapshot with { State = AiJobStates.Running, StartedAt = startedAt };
            }

            await PersistAsync(runtime, CancellationToken.None).ConfigureAwait(false);
            await _events.PublishSafeAsync(new AiBackgroundJobStatusChangedEvent
            {
                SourcePluginId = AiContainerSdkInfo.RootPluginId,
                ProjectId = runtime.Definition.ProjectId,
                ExperimentId = runtime.Definition.ExperimentId,
                TrainingJobId = runtime.Definition.Id,
                JobType = JobType,
                PreviousState = AiJobStates.Queued,
                State = AiJobStates.Running,
                Message = "Training started."
            }, runtime.ProjectRootPath).ConfigureAwait(false);
            await _events.PublishSafeAsync(new AiTrainingStartedEvent
            {
                SourcePluginId = AiContainerSdkInfo.RootPluginId,
                ProjectId = runtime.Definition.ProjectId,
                ExperimentId = runtime.Definition.ExperimentId,
                TrainingJobId = runtime.Definition.Id,
                ExecutorId = runtime.Executor.Id,
                Definition = runtime.Definition
            }, runtime.ProjectRootPath).ConfigureAwait(false);

            var startContext = new AiTrainingJobStartContext
            {
                Job = runtime.Definition,
                Project = runtime.Project,
                Experiment = runtime.Experiment,
                ProjectRootPath = runtime.ProjectRootPath,
                WorkingDirectory = runtime.WorkingDirectory,
                Sink = new JobSink(this, runtime)
            };

            var run = await runtime.Executor.StartAsync(startContext, jobToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException($"Training executor '{runtime.Executor.Id}' returned no run handle.");
            lock (runtime.Sync)
            {
                runtime.Run = run;
                runtime.Snapshot = runtime.Snapshot with
                {
                    SupportsPause = run.SupportsPause,
                    SupportsResume = run.SupportsResume
                };
            }

            await PersistAsync(runtime, CancellationToken.None).ConfigureAwait(false);

            if (jobToken.IsCancellationRequested)
            {
                // Cancellation was requested while StartAsync was returning; make sure the run observes it.
                try
                {
                    await run.CancelAsync(CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    _logger.Warn($"Training executor '{runtime.Executor.Id}' threw while cancelling job '{runtime.Definition.Id}': {ex.Message}");
                }
            }

            AiTrainingJobResult result;
            try
            {
                result = await run.Completion.ConfigureAwait(false)
                    ?? throw new InvalidOperationException("Training run completed without a result.");
            }
            catch (OperationCanceledException)
            {
                await FinalizeCancelledAsync(runtime, "Training was cancelled.").ConfigureAwait(false);
                return;
            }

            if (jobToken.IsCancellationRequested || Volatile.Read(ref runtime.CancelRequested))
            {
                await FinalizeCancelledAsync(runtime, "Training was cancelled.").ConfigureAwait(false);
                return;
            }

            if (result.Success)
            {
                await FinalizeSucceededAsync(runtime, result).ConfigureAwait(false);
            }
            else
            {
                var failure = result.Failure ?? BuildFailure(
                    runtime,
                    AiFailureCategories.Training,
                    AiErrorCodes.TrainingFailed,
                    "Training finished without reporting success. Inspect the job telemetry and the executor's logs for details.",
                    retryable: false);
                await FinalizeFailedAsync(runtime, failure, result.Warnings, result.Metrics).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (jobToken.IsCancellationRequested)
        {
            await FinalizeCancelledAsync(runtime, "Training was cancelled.").ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _logger.Error($"Training job '{runtime.Definition.Id}' failed unexpectedly: {ex.Message}", ex);
            var failure = BuildFailure(
                runtime,
                AiFailureCategories.Training,
                AiErrorCodes.TrainingFailed,
                $"Training failed: {ex.Message}",
                retryable: false,
                diagnostics: [new AiDiagnostic { Name = "exceptionType", Message = ex.GetType().FullName }]);
            await FinalizeFailedAsync(runtime, failure, [], null).ConfigureAwait(false);
        }
        finally
        {
            lock (_gate)
            {
                if (_active.TryGetValue(runtime.Definition.Id, out var current) && ReferenceEquals(current, runtime))
                {
                    _active.Remove(runtime.Definition.Id);
                }
            }

            var run = runtime.Run;
            if (run is IAsyncDisposable asyncDisposable)
            {
                try { await asyncDisposable.DisposeAsync().ConfigureAwait(false); } catch (Exception ex) when (ex is not OutOfMemoryException) { _logger.Warn($"Disposing training run '{runtime.Definition.Id}' failed: {ex.Message}"); }
            }
            else if (run is IDisposable disposable)
            {
                try { disposable.Dispose(); } catch (Exception ex) when (ex is not OutOfMemoryException) { _logger.Warn($"Disposing training run '{runtime.Definition.Id}' failed: {ex.Message}"); }
            }
        }
    }

    private async Task FinalizeSucceededAsync(JobRuntime runtime, AiTrainingJobResult result)
    {
        var completedAt = DateTimeOffset.UtcNow;
        var durationMs = ElapsedMs(runtime, completedAt);
        var warnings = MergeWarnings(runtime, result.Warnings);
        var artifactIds = new List<string>();

        foreach (var registration in result.Artifacts)
        {
            try
            {
                var artifact = await _artifacts.RegisterAsync(
                    runtime.Paths,
                    runtime.Definition.ProjectId,
                    registration,
                    runtime.Definition.ExperimentId,
                    runtime.Definition.Id,
                    CancellationToken.None).ConfigureAwait(false);
                artifactIds.Add(artifact.Id);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                warnings.Add($"Artifact '{registration.Kind}' at '{registration.Path}' could not be registered: {ex.Message}");
            }
        }

        var finalResult = result with { Warnings = warnings };
        bool stateChanged;
        var previousState = AiJobStates.Running;
        lock (runtime.Sync)
        {
            previousState = runtime.Snapshot.State;
            stateChanged = !AiJobStates.IsTerminal(previousState);
            if (stateChanged)
            {
                var progress = runtime.Snapshot.Progress ?? new AiJobProgress();
                runtime.Snapshot = runtime.Snapshot with
                {
                    State = AiJobStates.Succeeded,
                    CompletedAt = completedAt,
                    DurationMs = durationMs,
                    Warnings = warnings,
                    Result = finalResult,
                    ArtifactIds = runtime.Snapshot.ArtifactIds.Concat(artifactIds).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
                    Progress = progress with { Percent = 100, Message = progress.Message ?? "Training completed." }
                };
            }
        }

        if (!stateChanged)
        {
            return;
        }

        await PersistAsync(runtime, CancellationToken.None).ConfigureAwait(false);
        await UpdateExperimentAfterCompletionAsync(runtime, experiment =>
        {
            var merged = experiment.ArtifactIds.Concat(artifactIds).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var updated = experiment with
            {
                ArtifactIds = merged,
                TrainingDurationMs = durationMs,
                Warnings = experiment.Warnings.Concat(warnings).Distinct(StringComparer.Ordinal).ToList(),
                Failure = null
            };
            return updated.Status == AiExperimentStatuses.Training
                ? updated with { Status = AiExperimentStatuses.Completed }
                : updated;
        }).ConfigureAwait(false);

        await PublishTerminalEventsAsync(runtime, previousState, AiJobStates.Succeeded, durationMs,
            () => _events.PublishSafeAsync(new AiTrainingCompletedEvent
            {
                SourcePluginId = AiContainerSdkInfo.RootPluginId,
                ProjectId = runtime.Definition.ProjectId,
                ExperimentId = runtime.Definition.ExperimentId,
                TrainingJobId = runtime.Definition.Id,
                Result = finalResult,
                DurationMs = durationMs
            }, runtime.ProjectRootPath),
            () => _events.PublishSafeAsync(new AiBackgroundJobCompletedEvent
            {
                SourcePluginId = AiContainerSdkInfo.RootPluginId,
                ProjectId = runtime.Definition.ProjectId,
                ExperimentId = runtime.Definition.ExperimentId,
                TrainingJobId = runtime.Definition.Id,
                JobType = JobType,
                DurationMs = durationMs,
                Summary = result.Summary ?? "Training completed."
            }, runtime.ProjectRootPath)).ConfigureAwait(false);
    }

    private async Task FinalizeFailedAsync(JobRuntime runtime, AiFailure failure, IReadOnlyList<string>? extraWarnings, IReadOnlyDictionary<string, double>? metrics)
    {
        var completedAt = DateTimeOffset.UtcNow;
        var durationMs = ElapsedMs(runtime, completedAt);
        var warnings = MergeWarnings(runtime, extraWarnings ?? []);
        var normalizedFailure = failure with
        {
            ProjectId = failure.ProjectId ?? runtime.Definition.ProjectId,
            ExperimentId = failure.ExperimentId ?? runtime.Definition.ExperimentId,
            TrainingJobId = failure.TrainingJobId ?? runtime.Definition.Id
        };
        var result = new AiTrainingJobResult
        {
            Success = false,
            Failure = normalizedFailure,
            Warnings = warnings,
            Metrics = metrics ?? new Dictionary<string, double>()
        };

        bool stateChanged;
        var previousState = AiJobStates.Running;
        lock (runtime.Sync)
        {
            previousState = runtime.Snapshot.State;
            stateChanged = !AiJobStates.IsTerminal(previousState);
            if (stateChanged)
            {
                runtime.Snapshot = runtime.Snapshot with
                {
                    State = AiJobStates.Failed,
                    CompletedAt = completedAt,
                    DurationMs = durationMs,
                    Warnings = warnings,
                    Failure = normalizedFailure,
                    Result = result
                };
            }
        }

        if (!stateChanged)
        {
            return;
        }

        await PersistAsync(runtime, CancellationToken.None).ConfigureAwait(false);
        await UpdateExperimentAfterCompletionAsync(runtime, experiment => experiment with
        {
            Status = AiExperimentStatuses.Failed,
            Failure = normalizedFailure,
            TrainingDurationMs = durationMs,
            Warnings = experiment.Warnings.Concat(warnings).Distinct(StringComparer.Ordinal).ToList()
        }).ConfigureAwait(false);

        await PublishTerminalEventsAsync(runtime, previousState, AiJobStates.Failed, durationMs,
            () => _events.PublishSafeAsync(new AiTrainingFailedEvent
            {
                SourcePluginId = AiContainerSdkInfo.RootPluginId,
                ProjectId = runtime.Definition.ProjectId,
                ExperimentId = runtime.Definition.ExperimentId,
                TrainingJobId = runtime.Definition.Id,
                Failure = normalizedFailure,
                DurationMs = durationMs
            }, runtime.ProjectRootPath),
            () => _events.PublishSafeAsync(new AiBackgroundJobFailedEvent
            {
                SourcePluginId = AiContainerSdkInfo.RootPluginId,
                ProjectId = runtime.Definition.ProjectId,
                ExperimentId = runtime.Definition.ExperimentId,
                TrainingJobId = runtime.Definition.Id,
                JobType = JobType,
                DurationMs = durationMs,
                Failure = normalizedFailure
            }, runtime.ProjectRootPath)).ConfigureAwait(false);
    }

    private async Task FinalizeCancelledAsync(JobRuntime runtime, string reason)
    {
        var completedAt = DateTimeOffset.UtcNow;
        var durationMs = ElapsedMs(runtime, completedAt);
        var warnings = MergeWarnings(runtime, [reason]);

        bool stateChanged;
        var previousState = AiJobStates.Running;
        lock (runtime.Sync)
        {
            previousState = runtime.Snapshot.State;
            stateChanged = !AiJobStates.IsTerminal(previousState);
            if (stateChanged)
            {
                runtime.Snapshot = runtime.Snapshot with
                {
                    State = AiJobStates.Cancelled,
                    CompletedAt = completedAt,
                    DurationMs = durationMs,
                    Warnings = warnings,
                    Failure = null,
                    Result = null
                };
            }
        }

        if (!stateChanged)
        {
            return;
        }

        await PersistAsync(runtime, CancellationToken.None).ConfigureAwait(false);
        await UpdateExperimentAfterCompletionAsync(runtime, experiment => experiment.Status == AiExperimentStatuses.Training
            ? experiment with
            {
                Status = AiExperimentStatuses.Cancelled,
                TrainingDurationMs = durationMs,
                Warnings = experiment.Warnings.Concat(warnings).Distinct(StringComparer.Ordinal).ToList()
            }
            : experiment).ConfigureAwait(false);

        await PublishTerminalEventsAsync(runtime, previousState, AiJobStates.Cancelled, durationMs,
            null,
            () => _events.PublishSafeAsync(new AiBackgroundJobCancelledEvent
            {
                SourcePluginId = AiContainerSdkInfo.RootPluginId,
                ProjectId = runtime.Definition.ProjectId,
                ExperimentId = runtime.Definition.ExperimentId,
                TrainingJobId = runtime.Definition.Id,
                JobType = JobType,
                DurationMs = durationMs,
                Reason = reason
            }, runtime.ProjectRootPath)).ConfigureAwait(false);
    }

    private async Task PublishTerminalEventsAsync(
        JobRuntime runtime,
        string previousState,
        string terminalState,
        long durationMs,
        Func<Task>? domainEvent,
        Func<Task> jobEvent)
    {
        await _events.PublishSafeAsync(new AiBackgroundJobStatusChangedEvent
        {
            SourcePluginId = AiContainerSdkInfo.RootPluginId,
            ProjectId = runtime.Definition.ProjectId,
            ExperimentId = runtime.Definition.ExperimentId,
            TrainingJobId = runtime.Definition.Id,
            JobType = JobType,
            PreviousState = previousState,
            State = terminalState,
            Message = $"Training job {terminalState} after {durationMs} ms."
        }, runtime.ProjectRootPath).ConfigureAwait(false);

        if (domainEvent is not null)
        {
            await domainEvent().ConfigureAwait(false);
        }

        await jobEvent().ConfigureAwait(false);
    }

    private async Task UpdateExperimentAfterCompletionAsync(JobRuntime runtime, Func<AiExperimentRecord, AiExperimentRecord> update)
    {
        try
        {
            await _experiments.UpdateAsync(runtime.Paths, runtime.Definition.ExperimentId, update, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _logger.Warn($"Could not update experiment '{runtime.Definition.ExperimentId}' after job '{runtime.Definition.Id}' finished: {ex.Message}");
        }
    }

    private async Task AppendExperimentArtifactsAsync(JobRuntime runtime, IEnumerable<string> artifactIds)
    {
        var ids = artifactIds.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (ids.Count == 0)
        {
            return;
        }

        await UpdateExperimentAfterCompletionAsync(runtime, experiment => experiment with
        {
            ArtifactIds = experiment.ArtifactIds.Concat(ids).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
        }).ConfigureAwait(false);
    }

    private async Task PersistAsync(JobRuntime runtime, CancellationToken cancellationToken)
    {
        using var lease = await _jobLocks.AcquireAsync(runtime.Paths.JobFile(runtime.Definition.Id), cancellationToken).ConfigureAwait(false);
        AiTrainingJobSnapshot snapshot;
        lock (runtime.Sync)
        {
            snapshot = runtime.Snapshot;
        }

        await AtomicFile.WriteJsonAsync(runtime.Paths.JobFile(runtime.Definition.Id), snapshot, cancellationToken).ConfigureAwait(false);
    }

    private async Task<AiTrainingJobSnapshot> LoadPersistedAsync(AiProjectPaths paths, string jobId, CancellationToken cancellationToken)
    {
        var file = paths.JobFile(jobId);
        using var lease = await _jobLocks.AcquireAsync(file, cancellationToken).ConfigureAwait(false);
        var snapshot = await AtomicFile.ReadJsonAsync<AiTrainingJobSnapshot>(file, cancellationToken).ConfigureAwait(false);
        if (snapshot is null || snapshot.Definition is null)
        {
            throw new AiCapabilityException(
                AiErrorCodes.JobNotFound,
                $"Training job '{jobId}' was not found in project '{paths.RelativePath}'. Use ai.training.list to see jobs.");
        }

        if (!AiJobStates.IsTerminal(snapshot.State))
        {
            var now = DateTimeOffset.UtcNow;
            var failure = new AiFailure
            {
                Stage = "training",
                Category = AiFailureCategories.HostRestart,
                Message = $"The job was '{snapshot.State}' when the AI container stopped and is no longer executing.",
                ErrorCode = AiJobStates.InterruptedErrorCode,
                ProjectId = snapshot.Definition.ProjectId,
                ExperimentId = snapshot.Definition.ExperimentId,
                TrainingJobId = snapshot.Definition.Id,
                Retryable = true,
                SuggestedActions =
                [
                    "Inspect persisted telemetry under .aio-ai/runs/{jobId}/telemetry.jsonl and any registered artifacts or checkpoints.",
                    "Submit a new training job for the same experiment to run it again."
                ]
            };
            snapshot = snapshot with
            {
                State = AiJobStates.Interrupted,
                CompletedAt = now,
                DurationMs = Math.Max(0, (long)(now - (snapshot.StartedAt ?? snapshot.QueuedAt)).TotalMilliseconds),
                Failure = failure,
                Result = null
            };
            await AtomicFile.WriteJsonAsync(file, snapshot, cancellationToken).ConfigureAwait(false);
            try
            {
                await _experiments.UpdateAsync(paths, snapshot.Definition.ExperimentId, experiment => experiment.Status == AiExperimentStatuses.Training
                    ? experiment with { Status = AiExperimentStatuses.Failed, Failure = failure }
                    : experiment, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                _logger.Warn($"Could not update experiment after detecting interrupted job '{jobId}': {ex.Message}");
            }
        }
        if (snapshot.LatestTelemetry is null)
        {
            var telemetry = await ReadLastTelemetryAsync(paths, jobId, cancellationToken).ConfigureAwait(false);
            if (telemetry is not null)
            {
                snapshot = snapshot with { LatestTelemetry = telemetry };
            }
        }

        return snapshot;
    }

    private static async Task<AiTrainingTelemetry?> ReadLastTelemetryAsync(AiProjectPaths paths, string jobId, CancellationToken cancellationToken)
    {
        var file = paths.TelemetryFile(jobId);
        if (!File.Exists(file))
        {
            return null;
        }

        var lines = await File.ReadAllLinesAsync(file, cancellationToken).ConfigureAwait(false);
        for (var index = lines.Length - 1; index >= 0; index--)
        {
            if (string.IsNullOrWhiteSpace(lines[index]))
            {
                continue;
            }

            try
            {
                var sample = JsonSerializer.Deserialize<AiTrainingTelemetry>(lines[index], AioJson.Options);
                if (sample is not null)
                {
                    return sample;
                }
            }
            catch (JsonException)
            {
                // Try the previous line.
            }
        }

        return null;
    }

    private AiFailure BuildFailure(
        JobRuntime runtime,
        string category,
        string errorCode,
        string message,
        bool retryable,
        IReadOnlyList<AiDiagnostic>? diagnostics = null)
    {
        var suggestions = new List<string>();
        if (category == AiFailureCategories.Training)
        {
            suggestions.Add("Inspect the job telemetry and logs, then check the training executor's diagnostics.");
            suggestions.Add("Verify dataset availability and available hardware with ai.hardware.discover before resubmitting.");
        }

        return new AiFailure
        {
            Stage = "training",
            Category = category,
            Message = message,
            ErrorCode = errorCode,
            ProjectId = runtime.Definition.ProjectId,
            ExperimentId = runtime.Definition.ExperimentId,
            TrainingJobId = runtime.Definition.Id,
            Diagnostics = diagnostics ?? [],
            SuggestedActions = suggestions,
            Retryable = retryable
        };
    }

    private static List<string> MergeWarnings(JobRuntime runtime, IReadOnlyList<string> additional)
    {
        List<string> existing;
        lock (runtime.Sync)
        {
            existing = runtime.Snapshot.Warnings.ToList();
        }

        foreach (var warning in additional)
        {
            if (!string.IsNullOrWhiteSpace(warning) && !existing.Contains(warning, StringComparer.Ordinal))
            {
                existing.Add(warning);
            }
        }

        return existing;
    }

    private static long ElapsedMs(JobRuntime runtime, DateTimeOffset now)
    {
        DateTimeOffset start;
        lock (runtime.Sync)
        {
            start = runtime.Snapshot.StartedAt ?? runtime.Snapshot.QueuedAt;
        }

        return Math.Max(0, (long)(now - start).TotalMilliseconds);
    }

    private static AiTrainingJobSnapshot SnapshotOf(JobRuntime runtime)
    {
        lock (runtime.Sync)
        {
            return runtime.Snapshot;
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        List<JobRuntime> active;
        lock (_gate)
        {
            active = _active.Values.ToList();
        }

        try
        {
            _lifetime.Cancel();
        }
        catch (AggregateException ex)
        {
            _logger.Warn($"Cancellation callbacks threw during AI container shutdown: {ex.Message}");
        }

        foreach (var runtime in active)
        {
            lock (runtime.Sync)
            {
                runtime.CancelRequested = true;
            }

            var run = runtime.Run;
            if (run is not null)
            {
                try
                {
                    await run.CancelAsync(CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    _logger.Warn($"Cancelling job '{runtime.Definition.Id}' during shutdown failed: {ex.Message}");
                }
            }
        }

        var runners = active.Where(item => item.Runner is not null).Select(item => item.Runner!).ToArray();
        if (runners.Length > 0)
        {
            try
            {
                await Task.WhenAny(Task.WhenAll(runners), Task.Delay(TimeSpan.FromSeconds(5))).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                _logger.Warn($"Waiting for training jobs during shutdown observed an error: {ex.Message}");
            }
        }
    }

    private sealed class JobRuntime
    {
        public required AiProjectPaths Paths { get; init; }
        public required AiProject Project { get; init; }
        public required AiExperimentRecord Experiment { get; init; }
        public required AiTrainingJobDefinition Definition { get; init; }
        public required IAiTrainingJobExecutor Executor { get; init; }
        public required string ProjectRootPath { get; init; }
        public required string WorkingDirectory { get; init; }
        public required AiTrainingJobSnapshot Snapshot { get; set; }
        public CancellationTokenSource Cancellation { get; set; } = null!;
        public object Sync { get; } = new();
        public IAiTrainingJobRun? Run { get; set; }
        public Task? Runner { get; set; }
        public bool CancelRequested;
    }

    /// <summary>Sink implementation that persists reports and publishes training events.</summary>
    private sealed class JobSink(TrainingJobManager manager, JobRuntime runtime) : IAiTrainingJobSink
    {
        public async Task ReportProgressAsync(AiJobProgress progress, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(progress);
            bool terminal;
            lock (runtime.Sync)
            {
                terminal = AiJobStates.IsTerminal(runtime.Snapshot.State);
                if (!terminal)
                {
                    runtime.Snapshot = runtime.Snapshot with { Progress = progress };
                }
            }

            if (terminal)
            {
                return;
            }

            await manager.PersistAsync(runtime, CancellationToken.None).ConfigureAwait(false);
            await manager._events.PublishSafeAsync(new AiTrainingProgressEvent
            {
                SourcePluginId = AiContainerSdkInfo.RootPluginId,
                ProjectId = runtime.Definition.ProjectId,
                ExperimentId = runtime.Definition.ExperimentId,
                TrainingJobId = runtime.Definition.Id,
                Progress = progress
            }, runtime.ProjectRootPath).ConfigureAwait(false);
        }

        public async Task ReportTelemetryAsync(AiTrainingTelemetry telemetry, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(telemetry);
            bool terminal;
            lock (runtime.Sync)
            {
                terminal = AiJobStates.IsTerminal(runtime.Snapshot.State);
                if (!terminal)
                {
                    runtime.Snapshot = runtime.Snapshot with { LatestTelemetry = telemetry };
                }
            }

            if (terminal)
            {
                return;
            }

            var line = JsonSerializer.Serialize(telemetry, AioJson.Options);
            await AtomicFile.AppendLineAsync(runtime.Paths.TelemetryFile(runtime.Definition.Id), line, CancellationToken.None).ConfigureAwait(false);
            await manager._events.PublishSafeAsync(new AiTrainingTelemetryEvent
            {
                SourcePluginId = AiContainerSdkInfo.RootPluginId,
                ProjectId = runtime.Definition.ProjectId,
                ExperimentId = runtime.Definition.ExperimentId,
                TrainingJobId = runtime.Definition.Id,
                Telemetry = telemetry
            }, runtime.ProjectRootPath).ConfigureAwait(false);
        }

        public async Task ReportCheckpointAsync(AiCheckpointInfo checkpoint, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(checkpoint);
            var metadata = checkpoint.Metadata.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
            if (checkpoint.Epoch is not null)
            {
                metadata["epoch"] = JsonSerializer.SerializeToElement(checkpoint.Epoch.Value, AioJson.Options);
            }

            if (checkpoint.Step is not null)
            {
                metadata["step"] = JsonSerializer.SerializeToElement(checkpoint.Step.Value, AioJson.Options);
            }

            AiModelArtifact artifact;
            try
            {
                artifact = await manager._artifacts.RegisterAsync(
                    runtime.Paths,
                    runtime.Definition.ProjectId,
                    new AiModelArtifactRegistration
                    {
                        Kind = AiArtifactKinds.Checkpoint,
                        Path = checkpoint.Path,
                        Name = checkpoint.Name,
                        Format = checkpoint.Format,
                        Metadata = metadata
                    },
                    runtime.Definition.ExperimentId,
                    runtime.Definition.Id,
                    CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                manager._logger.Warn($"Checkpoint '{checkpoint.Path}' for job '{runtime.Definition.Id}' could not be registered: {ex.Message}");
                await ReportWarningInternalAsync($"Checkpoint '{checkpoint.Path}' could not be registered: {ex.Message}");
                return;
            }

            bool terminal;
            lock (runtime.Sync)
            {
                terminal = AiJobStates.IsTerminal(runtime.Snapshot.State);
                if (!terminal)
                {
                    runtime.Snapshot = runtime.Snapshot with
                    {
                        ArtifactIds = runtime.Snapshot.ArtifactIds.Contains(artifact.Id, StringComparer.OrdinalIgnoreCase)
                            ? runtime.Snapshot.ArtifactIds
                            : runtime.Snapshot.ArtifactIds.Append(artifact.Id).ToList()
                    };
                }
            }

            await manager.AppendExperimentArtifactsAsync(runtime, [artifact.Id]).ConfigureAwait(false);
            if (!terminal)
            {
                await manager.PersistAsync(runtime, CancellationToken.None).ConfigureAwait(false);
            }

            await manager._events.PublishSafeAsync(new AiCheckpointCreatedEvent
            {
                SourcePluginId = AiContainerSdkInfo.RootPluginId,
                ProjectId = runtime.Definition.ProjectId,
                ExperimentId = runtime.Definition.ExperimentId,
                TrainingJobId = runtime.Definition.Id,
                Checkpoint = checkpoint,
                ArtifactId = artifact.Id
            }, runtime.ProjectRootPath).ConfigureAwait(false);
        }

        public async Task ReportWarningAsync(string message, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return;
            }

            await ReportWarningInternalAsync(message.Trim()).ConfigureAwait(false);
            manager._logger.Warn($"Training job '{runtime.Definition.Id}' warning: {message}");
        }

        private async Task ReportWarningInternalAsync(string message)
        {
            bool terminal;
            bool added = false;
            lock (runtime.Sync)
            {
                terminal = AiJobStates.IsTerminal(runtime.Snapshot.State);
                if (!terminal && !runtime.Snapshot.Warnings.Contains(message, StringComparer.Ordinal))
                {
                    runtime.Snapshot = runtime.Snapshot with { Warnings = runtime.Snapshot.Warnings.Append(message).ToList() };
                    added = true;
                }
            }

            if (added)
            {
                await manager.PersistAsync(runtime, CancellationToken.None).ConfigureAwait(false);
            }
        }
    }
}
