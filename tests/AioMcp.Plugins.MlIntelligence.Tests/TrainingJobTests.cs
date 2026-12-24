using AioMcp.MlIntelligence.Sdk.Abstractions;
using AioMcp.MlIntelligence.Sdk.Eventing;

namespace AioMcp.Plugins.MlIntelligence.Tests;

public sealed class TrainingJobTests
{
    private static async Task<string> CreateProjectAndExperimentAsync(AiTestHarness harness)
    {
        await harness.CreateProjectAsync();
        var created = await harness.CreateExperimentAsync();
        return created["experiment"]!["id"]!.GetValue<string>();
    }

    private static async Task<JsonNode> WaitForTerminalStatusAsync(AiTestHarness harness, string jobId, TimeSpan? timeout = null)
    {
        JsonNode? last = null;
        await AiTestHarness.WaitUntilAsync(async () =>
        {
            last = await harness.InvokeOkAsync(CapabilityIds.TrainingStatus, new { jobId });
            return last["terminal"]!.GetValue<bool>();
        }, $"training job '{jobId}' to reach a terminal state", timeout);
        return last!;
    }

    [Fact]
    public async Task Training_submit_runs_in_background_and_survives_request_cancellation()
    {
        await using var harness = AiTestHarness.Create();
        var experimentId = await CreateProjectAndExperimentAsync(harness);
        var executor = new ControllableTrainingExecutor();
        harness.Registry.Register(executor, "test.trainer.plugin");

        using var requestCancellation = new CancellationTokenSource();
        var submit = await harness.InvokeAsync(CapabilityIds.TrainingSubmit, new { experimentId }, requestCancellation.Token);
        Assert.True(submit.Success, submit.Error);
        var output = submit.Output!;
        var jobId = output["jobId"]!.GetValue<string>();
        Assert.StartsWith("job_", jobId);
        Assert.Equal("test.controllable", output["executorId"]!.GetValue<string>());
        Assert.Contains(output["status"]!.GetValue<string>(), new[] { AiJobStates.Queued, AiJobStates.Running });
        Assert.Contains("background", output["message"]!.GetValue<string>(), StringComparison.OrdinalIgnoreCase);
        Assert.Empty(output["warnings"]!.AsArray());
        var job = output["job"]!;
        Assert.Equal($".aio-ai/runs/{jobId}", job["definition"]!["outputDirectory"]!.GetValue<string>());
        Assert.Equal("0.01", job["definition"]!["hyperparameters"]!["learningRate"]!.ToString());
        Assert.Equal(2, job["definition"]!["hyperparameters"]!["epochs"]!.GetValue<int>());
        Assert.Equal(42, Assert.Single(job["definition"]!["seeds"]!.AsArray())!.GetValue<int>());
        Assert.NotNull(job["hardware"]!["cpu"]);

        // The MCP request that submitted the job is cancelled immediately after acceptance.
        requestCancellation.Cancel();
        await executor.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await executor.ProgressReported.Task.WaitAsync(TimeSpan.FromSeconds(10));

        // The job has its own lifetime: it keeps running with its gate closed and is not cancelled.
        var status = await harness.InvokeOkAsync(CapabilityIds.TrainingStatus, new { jobId });
        Assert.Equal(AiJobStates.Running, status["status"]!.GetValue<string>());
        Assert.False(status["terminal"]!.GetValue<bool>());
        Assert.Equal(10, status["job"]!["progress"]!["percent"]!.GetValue<double>());
        Assert.False(executor.CancelCalled.Task.IsCompleted);
        await Task.Delay(150);
        status = await harness.InvokeOkAsync(CapabilityIds.TrainingStatus, new { jobId });
        Assert.Equal(AiJobStates.Running, status["status"]!.GetValue<string>());
        Assert.True(requestCancellation.IsCancellationRequested);

        // The job ran with its own working directory inside the run directory.
        Assert.NotNull(executor.LastContext);
        Assert.Equal(Path.Combine(harness.RootPath, ".aio-ai", "runs", jobId), executor.LastContext!.WorkingDirectory);
        Assert.Equal(harness.RootPath, executor.LastContext.ProjectRootPath);
        Assert.Equal(experimentId, executor.LastContext.Experiment.Id);
        Assert.Equal("0.01", executor.LastContext.Job.Hyperparameters["learningRate"].GetDouble().ToString(System.Globalization.CultureInfo.InvariantCulture));

        // Events for submission and start are already visible on the core event bus.
        var submitted = Assert.Single(harness.Events<AiBackgroundJobSubmittedEvent>(), evt => evt.TrainingJobId == jobId);
        Assert.Equal(jobId, submitted.Definition.Id);
        Assert.Equal("training", submitted.JobType);
        var started = Assert.Single(harness.Events<AiTrainingStartedEvent>(), evt => evt.TrainingJobId == jobId);
        Assert.Equal("test.controllable", started.ExecutorId);
        Assert.Contains(harness.Events<AiBackgroundJobStatusChangedEvent>(), evt => evt.TrainingJobId == jobId && evt.PreviousState == AiJobStates.Queued && evt.State == AiJobStates.Running);

        // Releasing the gate lets the background job finish and update history asynchronously.
        executor.Gate.TrySetResult();
        var terminal = await WaitForTerminalStatusAsync(harness, jobId);
        Assert.Equal(AiJobStates.Succeeded, terminal["status"]!.GetValue<string>());
        Assert.True(terminal["terminal"]!.GetValue<bool>());
        var finalJob = terminal["job"]!;
        Assert.True(finalJob["result"]!["success"]!.GetValue<bool>());
        Assert.Equal(0.25, finalJob["result"]!["metrics"]!["validationLoss"]!.GetValue<double>(), 3);
        Assert.Equal("Controllable run completed.", finalJob["result"]!["summary"]!.GetValue<string>());
        Assert.NotNull(finalJob["startedAt"]);
        Assert.NotNull(finalJob["completedAt"]);
        Assert.True(finalJob["durationMs"]!.GetValue<long>() >= 0);
        Assert.True(finalJob["supportsPause"]!.GetValue<bool>());
        Assert.True(finalJob["supportsResume"]!.GetValue<bool>());
        Assert.True(File.Exists(Path.Combine(harness.RootPath, ".aio-ai", "runs", jobId, "job.json")));

        // Completion events are published after the experiment and snapshot are updated.
        var completedEvent = await harness.WaitForEventAsync<AiTrainingCompletedEvent>(evt => evt.TrainingJobId == jobId);
        Assert.True(completedEvent.Result.Success);
        Assert.Equal(0.9, completedEvent.Result.Metrics["accuracy"], 3);
        var jobCompletedEvent = await harness.WaitForEventAsync<AiBackgroundJobCompletedEvent>(evt => evt.TrainingJobId == jobId);
        Assert.Equal("training", jobCompletedEvent.JobType);

        var experiment = await harness.InvokeOkAsync(CapabilityIds.ExperimentGet, new { experimentId });
        Assert.Equal(AiExperimentStatuses.Completed, experiment["experiment"]!["status"]!.GetValue<string>());
        Assert.Contains(jobId, experiment["experiment"]!["trainingJobIds"]!.AsArray().Select(node => node!.GetValue<string>()));
        Assert.NotNull(experiment["experiment"]!["trainingDurationMs"]);
        Assert.Equal(AiJobStates.Succeeded, Assert.Single(experiment["jobs"]!.AsArray())!["state"]!.GetValue<string>());
        Assert.DoesNotContain(harness.Events<AiBackgroundJobFailedEvent>(), evt => evt.TrainingJobId == jobId);
        Assert.DoesNotContain(harness.Events<AiBackgroundJobCancelledEvent>(), evt => evt.TrainingJobId == jobId);
        Assert.Contains(harness.Events<AiBackgroundJobStatusChangedEvent>(), evt => evt.TrainingJobId == jobId && evt.PreviousState == AiJobStates.Running && evt.State == AiJobStates.Succeeded);
        Assert.Contains(harness.Events<AiCapabilityExecutedEvent>(), evt => evt.CapabilityId == CapabilityIds.TrainingSubmit && evt.Succeeded);
    }

    [Fact]
    public async Task Training_reports_telemetry_checkpoints_and_artifacts()
    {
        await using var harness = AiTestHarness.Create();
        var experimentId = await CreateProjectAndExperimentAsync(harness);
        var observer = new RecordingObservabilityProvider();
        harness.Registry.Register(observer, "test.observer.plugin");
        var executor = new RichTrainingExecutor();
        harness.Registry.Register(executor, "test.trainer.plugin");

        var submit = await harness.InvokeOkAsync(CapabilityIds.TrainingSubmit, new { experimentId });
        var jobId = submit["jobId"]!.GetValue<string>();
        Assert.Equal("test.rich", submit["executorId"]!.GetValue<string>());
        Assert.Contains("Validation split is small; metrics may be noisy.", submit["warnings"]!.AsArray().Select(node => node!.GetValue<string>()));

        var terminal = await WaitForTerminalStatusAsync(harness, jobId);
        Assert.Equal(AiJobStates.Succeeded, terminal["status"]!.GetValue<string>());
        var job = terminal["job"]!;
        Assert.Equal(100, job["progress"]!["percent"]!.GetValue<double>());
        Assert.Equal(0.35, job["latestTelemetry"]!["validationLoss"]!.GetValue<double>(), 3);
        Assert.Equal(2, job["artifactIds"]!.AsArray().Count);
        var warnings = job["warnings"]!.AsArray().Select(node => node!.GetValue<string>()).ToList();
        Assert.Contains("Early stopping is not configured.", warnings);
        Assert.Contains("Checkpoint selection is pending final evaluation.", warnings);
        Assert.Equal(0.35, job["result"]!["metrics"]!["validationLoss"]!.GetValue<double>(), 3);
        Assert.Equal(0.92, job["result"]!["metrics"]!["accuracy"]!.GetValue<double>(), 3);
        Assert.Equal("Rich training run completed.", job["result"]!["summary"]!.GetValue<string>());
        Assert.Equal(AiArtifactKinds.FinalModel, Assert.Single(job["result"]!["artifacts"]!.AsArray())!["kind"]!.GetValue<string>());

        // Telemetry history: all samples, most recent when limited, and filtering by timestamp.
        var telemetry = await harness.InvokeOkAsync(CapabilityIds.TrainingTelemetry, new { jobId });
        Assert.Equal(2, telemetry["count"]!.GetValue<int>());
        Assert.Equal(AiJobStates.Succeeded, telemetry["status"]!.GetValue<string>());
        var samples = telemetry["telemetry"]!.AsArray();
        Assert.Equal(1, samples[0]!["epoch"]!.GetValue<int>());
        Assert.Equal(0.9, samples[0]!["trainingLoss"]!.GetValue<double>(), 3);
        Assert.Equal(0.001, samples[0]!["learningRate"]!.GetValue<double>(), 6);
        Assert.Equal(32, samples[0]!["batchSize"]!.GetValue<int>());
        Assert.Equal(120.5, samples[0]!["throughputSamplesPerSecond"]!.GetValue<double>(), 3);
        Assert.Equal(55, samples[0]!["resources"]!["cpuUtilizationPercent"]!.GetValue<double>(), 3);
        Assert.Equal(2.46, samples[0]!["metrics"]!["perplexity"]!.GetValue<double>(), 3);
        Assert.Equal(2, samples[1]!["epoch"]!.GetValue<int>());
        Assert.Equal(0.35, samples[1]!["validationLoss"]!.GetValue<double>(), 3);
        Assert.Equal(7.5, samples[1]!["metrics"]!["customMetric"]!.GetValue<double>(), 3);
        Assert.Equal(0.35, telemetry["latest"]!["validationLoss"]!.GetValue<double>(), 3);

        var limited = await harness.InvokeOkAsync(CapabilityIds.TrainingTelemetry, new { jobId, limit = 1 });
        Assert.Equal(1, limited["count"]!.GetValue<int>());
        Assert.Equal(2, limited["telemetry"]![0]!["epoch"]!.GetValue<int>());
        var firstTimestamp = DateTimeOffset.Parse(samples[0]!["timestamp"]!.GetValue<string>(), System.Globalization.CultureInfo.InvariantCulture);
        var after = await harness.InvokeOkAsync(CapabilityIds.TrainingTelemetry, new { jobId, after = firstTimestamp.ToString("O") });
        Assert.Equal(1, after["count"]!.GetValue<int>());
        Assert.Equal(2, after["telemetry"]![0]!["epoch"]!.GetValue<int>());
        await harness.InvokeFailAsync(CapabilityIds.TrainingTelemetry, new { jobId, after = "not-a-date" }, AiErrorCodes.InvalidArguments);

        // Checkpoint and final artifact are registered with provenance and linked to the experiment.
        var artifacts = await harness.InvokeOkAsync(CapabilityIds.ArtifactList, new { jobId });
        Assert.Equal(2, artifacts["count"]!.GetValue<int>());
        var checkpoint = Assert.Single(artifacts["artifacts"]!.AsArray(), node => node!["kind"]!.GetValue<string>() == AiArtifactKinds.Checkpoint)!;
        Assert.Equal("epoch-1", checkpoint["name"]!.GetValue<string>());
        Assert.Equal(".aio-ai/checkpoints/" + jobId + "-epoch1.bin", checkpoint["path"]!.GetValue<string>());
        Assert.Equal(experimentId, checkpoint["experimentId"]!.GetValue<string>());
        Assert.Equal(jobId, checkpoint["trainingJobId"]!.GetValue<string>());
        Assert.Equal(1, checkpoint["metadata"]!["epoch"]!.GetValue<int>());
        Assert.Equal("raw", checkpoint["format"]!.GetValue<string>());
        Assert.True(checkpoint["sizeBytes"]!.GetValue<long>() > 0);
        var finalModel = Assert.Single(artifacts["artifacts"]!.AsArray(), node => node!["kind"]!.GetValue<string>() == AiArtifactKinds.FinalModel)!;
        Assert.Equal("final model", finalModel["name"]!.GetValue<string>());
        Assert.Equal("raw", finalModel["format"]!.GetValue<string>());
        Assert.Equal(experimentId, finalModel["experimentId"]!.GetValue<string>());
        Assert.Equal(jobId, finalModel["trainingJobId"]!.GetValue<string>());

        var experiment = await harness.InvokeOkAsync(CapabilityIds.ExperimentGet, new { experimentId });
        var artifactIds = experiment["experiment"]!["artifactIds"]!.AsArray().Select(node => node!.GetValue<string>()).ToList();
        Assert.Equal(2, artifactIds.Count);
        Assert.Contains(checkpoint["id"]!.GetValue<string>(), artifactIds);
        Assert.Contains(finalModel["id"]!.GetValue<string>(), artifactIds);
        Assert.Equal(2, experiment["artifacts"]!.AsArray().Count);

        // Telemetry files are persisted under the run.
        var runDirectory = Path.Combine(harness.RootPath, ".aio-ai", "runs", jobId);
        var telemetryLines = await File.ReadAllLinesAsync(Path.Combine(runDirectory, "telemetry.jsonl"));
        Assert.Equal(2, telemetryLines.Length);
        Assert.True(File.Exists(Path.Combine(runDirectory, "job.json")));

        // Progress, telemetry, checkpoint and completion events were emitted in the right family.
        var jobProgress = harness.Events<AiTrainingProgressEvent>().Where(evt => evt.TrainingJobId == jobId).ToList();
        Assert.True(jobProgress.Count >= 2);
        Assert.Contains(jobProgress, evt => evt.Progress.Percent == 100);
        var telemetryEvents = harness.Events<AiTrainingTelemetryEvent>().Where(evt => evt.TrainingJobId == jobId).ToList();
        Assert.Equal(2, telemetryEvents.Count);
        Assert.Equal(1, telemetryEvents[0].Telemetry.Epoch);
        var checkpointEvent = Assert.Single(harness.Events<AiCheckpointCreatedEvent>(), evt => evt.TrainingJobId == jobId);
        Assert.Equal("epoch-1", checkpointEvent.Checkpoint.Name);
        Assert.Equal(checkpoint["id"]!.GetValue<string>(), checkpointEvent.ArtifactId);
        Assert.Equal(2, harness.Events<AiArtifactRegisteredEvent>().Count(evt => evt.TrainingJobId == jobId));
        var completed = await harness.WaitForEventAsync<AiTrainingCompletedEvent>(evt => evt.TrainingJobId == jobId);
        Assert.Equal(0.92, completed.Result.Metrics["accuracy"], 3);
        Assert.Contains("Checkpoint selection is pending final evaluation.", completed.Result.Warnings);
        await harness.WaitForEventAsync<AiBackgroundJobCompletedEvent>(evt => evt.TrainingJobId == jobId);
        Assert.Single(harness.Events<AiBackgroundJobCompletedEvent>(), evt => evt.TrainingJobId == jobId);
        Assert.DoesNotContain(harness.Events<AiTrainingFailedEvent>(), evt => evt.TrainingJobId == jobId);

        // Observability providers observed the same events published on the core bus.
        Assert.Contains(observer.Observed, evt => evt is AiTrainingCompletedEvent completedObserved && completedObserved.TrainingJobId == jobId);
        Assert.Contains(observer.Observed, evt => evt is AiTrainingTelemetryEvent);
        var orderedTypes = harness.AllEvents().Where(evt => evt is AiTrainingStartedEvent or AiTrainingProgressEvent or AiTrainingCompletedEvent && ((AiEvent)evt).TrainingJobId == jobId)
            .Select(evt => evt.EventType).ToList();
        Assert.True(orderedTypes.IndexOf(AiEventTypes.Training.Started) < orderedTypes.IndexOf(AiEventTypes.Training.Completed));
        var completedAt = File.ReadAllLines(Path.Combine(harness.RootPath, ".aio-ai", "telemetry", "events.jsonl"));
        Assert.Contains(completedAt, line => line.Contains("\"eventType\":\"ai.training.completed\"", StringComparison.Ordinal) && line.Contains(jobId, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Training_validation_errors_failures_and_missing_executors_are_structured()
    {
        await using var harness = AiTestHarness.Create();
        var experimentId = await CreateProjectAndExperimentAsync(harness);

        // No specialist training executor is installed.
        var missing = await harness.InvokeFailAsync(CapabilityIds.TrainingSubmit, new { experimentId }, AiErrorCodes.ExecutorNotFound);
        Assert.Contains("No training executor is registered", missing.Error);
        Assert.Contains("specialist", missing.Error, StringComparison.OrdinalIgnoreCase);
        var experimentBefore = await harness.InvokeOkAsync(CapabilityIds.ExperimentGet, new { experimentId });
        Assert.Empty(experimentBefore["experiment"]!["trainingJobIds"]!.AsArray());

        // Synchronous validation rejects bad configurations with errors and warnings.
        var invalidExecutor = new ControllableTrainingExecutor
        {
            Id = "test.invalid",
            ValidationResult = AiTrainingValidationResult.Invalid(["epochs must be positive"], ["learning rate looks high"])
        };
        using var invalidRegistration = harness.Registry.Register(invalidExecutor, "test.trainer.plugin");
        var invalid = await harness.InvokeFailAsync(CapabilityIds.TrainingSubmit, new { experimentId, executorId = "test.invalid" }, AiErrorCodes.ValidationFailed);
        Assert.Contains("epochs must be positive", invalid.Error);
        Assert.Contains("learning rate looks high", invalid.Warnings);
        Assert.Equal("0.01", invalidExecutor.LastValidation!.Job.Hyperparameters["learningRate"].GetDouble().ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(experimentId, invalidExecutor.LastValidation.Experiment.Id);
        var runsDirectory = Path.Combine(harness.RootPath, ".aio-ai", "runs");
        Assert.Empty(Directory.GetDirectories(runsDirectory));

        var throwingValidator = new ControllableTrainingExecutor
        {
            Id = "test.bad-validator",
            ValidationException = new InvalidOperationException("Cannot interpret hyperparameters.")
        };
        using var throwingRegistration = harness.Registry.Register(throwingValidator, "test.trainer.plugin");
        var validationCrash = await harness.InvokeFailAsync(CapabilityIds.TrainingSubmit, new { experimentId, executorId = "test.bad-validator" }, AiErrorCodes.ProviderFailed);
        Assert.Contains("Cannot interpret hyperparameters.", validationCrash.Error);

        // A crash while starting becomes a structured asynchronous job failure.
        var crashingExecutor = new ControllableTrainingExecutor
        {
            Id = "test.crashing",
            StartException = new InvalidOperationException("trainer crashed while launching")
        };
        using var crashingRegistration = harness.Registry.Register(crashingExecutor, "test.trainer.plugin");
        var crashSubmit = await harness.InvokeOkAsync(CapabilityIds.TrainingSubmit, new { experimentId, executorId = "test.crashing" });
        var crashJobId = crashSubmit["jobId"]!.GetValue<string>();
        var crashTerminal = await WaitForTerminalStatusAsync(harness, crashJobId);
        Assert.Equal(AiJobStates.Failed, crashTerminal["status"]!.GetValue<string>());
        var crashFailure = crashTerminal["job"]!["failure"]!;
        Assert.Equal(AiFailureCategories.Training, crashFailure["category"]!.GetValue<string>());
        Assert.Equal(AiErrorCodes.TrainingFailed, crashFailure["errorCode"]!.GetValue<string>());
        Assert.Contains("trainer crashed while launching", crashFailure["message"]!.GetValue<string>());
        Assert.Equal("training", crashFailure["stage"]!.GetValue<string>());
        Assert.Equal(crashJobId, crashFailure["trainingJobId"]!.GetValue<string>());
        Assert.Equal(experimentId, crashFailure["experimentId"]!.GetValue<string>());
        Assert.NotEmpty(crashFailure["suggestedActions"]!.AsArray());
        Assert.False(crashTerminal["job"]!["result"]!["success"]!.GetValue<bool>());
        var crashEvent = await harness.WaitForEventAsync<AiTrainingFailedEvent>(evt => evt.TrainingJobId == crashJobId);
        Assert.Equal(AiErrorCodes.TrainingFailed, crashEvent.Failure.ErrorCode);
        await harness.WaitForEventAsync<AiBackgroundJobFailedEvent>(evt => evt.TrainingJobId == crashJobId);
        Assert.Single(harness.Events<AiTrainingFailedEvent>(), evt => evt.TrainingJobId == crashJobId);
        Assert.Contains(harness.Events<AiBackgroundJobStatusChangedEvent>(), evt => evt.TrainingJobId == crashJobId && evt.State == AiJobStates.Failed);
        var failedExperiment = await harness.InvokeOkAsync(CapabilityIds.ExperimentGet, new { experimentId });
        Assert.Equal(AiExperimentStatuses.Failed, failedExperiment["experiment"]!["status"]!.GetValue<string>());
        Assert.Equal(crashJobId, failedExperiment["experiment"]!["failure"]!["trainingJobId"]!.GetValue<string>());

        // A trainer-reported failure preserves the structured failure details.
        var failingExecutor = new ControllableTrainingExecutor
        {
            Id = "test.reports-failure",
            ResultFactory = () => new AiTrainingJobResult
            {
                Success = false,
                Failure = new AiFailure
                {
                    Stage = "training",
                    Category = AiFailureCategories.Resource,
                    Message = "CUDA out of memory at batch size 64.",
                    ErrorCode = "out_of_memory",
                    SuggestedActions = ["Reduce batch size or sequence length."],
                    Retryable = true
                }
            }
        };
        using var failingRegistration = harness.Registry.Register(failingExecutor, "test.trainer.plugin");
        var failingSubmit = await harness.InvokeOkAsync(CapabilityIds.TrainingSubmit, new { experimentId, executorId = "test.reports-failure" });
        var failingJobId = failingSubmit["jobId"]!.GetValue<string>();
        await failingExecutor.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        failingExecutor.Gate.TrySetResult();
        var failingTerminal = await WaitForTerminalStatusAsync(harness, failingJobId);
        Assert.Equal(AiJobStates.Failed, failingTerminal["status"]!.GetValue<string>());
        var reportedFailure = failingTerminal["job"]!["failure"]!;
        Assert.Equal(AiFailureCategories.Resource, reportedFailure["category"]!.GetValue<string>());
        Assert.Equal("out_of_memory", reportedFailure["errorCode"]!.GetValue<string>());
        Assert.True(reportedFailure["retryable"]!.GetValue<bool>());
        Assert.Equal(new[] { "Reduce batch size or sequence length." }, reportedFailure["suggestedActions"]!.AsArray().Select(node => node!.GetValue<string>()));
        Assert.Equal(experimentId, reportedFailure["experimentId"]!.GetValue<string>());
        Assert.Equal(failingJobId, reportedFailure["trainingJobId"]!.GetValue<string>());
        var reportedEvent = await harness.WaitForEventAsync<AiTrainingFailedEvent>(evt => evt.TrainingJobId == failingJobId && evt.Failure.ErrorCode == "out_of_memory");
        Assert.Equal(AiFailureCategories.Resource, reportedEvent.Failure.Category);
        Assert.Single(harness.Events<AiTrainingFailedEvent>(), evt => evt.TrainingJobId == failingJobId);

        // Unknown and malformed job identifiers are handled consistently.
        var unknownStatus = await harness.InvokeFailAsync(CapabilityIds.TrainingStatus, new { jobId = "job_missing" }, AiErrorCodes.JobNotFound);
        Assert.Contains("ai.training.list", unknownStatus.Error);
        await harness.InvokeFailAsync(CapabilityIds.TrainingTelemetry, new { jobId = "job_missing" }, AiErrorCodes.JobNotFound);
        await harness.InvokeFailAsync(CapabilityIds.TrainingControl, new { jobId = "job_missing", action = "cancel" }, AiErrorCodes.JobNotFound);
        await harness.InvokeFailAsync(CapabilityIds.TrainingStatus, new { jobId = "../escape" }, AiErrorCodes.InvalidArguments);
        await harness.InvokeFailAsync(CapabilityIds.TrainingControl, new { jobId = failingJobId, action = "explode" }, AiErrorCodes.InvalidArguments);
        await harness.InvokeFailAsync(CapabilityIds.TrainingList, new { state = "made-up" }, AiErrorCodes.InvalidArguments);
    }

    [Fact]
    public async Task Training_pause_resume_cancel_respect_executor_support_and_emit_lifecycle_events()
    {
        await using var harness = AiTestHarness.Create();
        var experimentId = await CreateProjectAndExperimentAsync(harness);
        var executor = new ControllableTrainingExecutor { SupportsPause = true, SupportsResume = true };
        using var registration = harness.Registry.Register(executor, "test.trainer.plugin");

        var submit = await harness.InvokeOkAsync(CapabilityIds.TrainingSubmit, new { experimentId });
        var jobId = submit["jobId"]!.GetValue<string>();
        await executor.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await AiTestHarness.WaitUntilAsync(async () =>
        {
            var status = await harness.InvokeOkAsync(CapabilityIds.TrainingStatus, new { jobId });
            return status["status"]!.GetValue<string>() == AiJobStates.Running;
        }, "job to report running");

        var resumeWhileRunning = await harness.InvokeFailAsync(CapabilityIds.TrainingControl, new { jobId, action = "resume" }, AiErrorCodes.JobNotPaused);
        Assert.Contains("not paused", resumeWhileRunning.Error);

        var paused = await harness.InvokeOkAsync(CapabilityIds.TrainingControl, new { jobId, action = "pause" });
        Assert.Equal(AiJobStates.Paused, paused["status"]!.GetValue<string>());
        Assert.False(paused["terminal"]!.GetValue<bool>());
        Assert.True(paused["job"]!["supportsPause"]!.GetValue<bool>());
        Assert.True(paused["job"]!["supportsResume"]!.GetValue<bool>());
        Assert.True(executor.PauseCalled.Task.IsCompleted);
        await executor.PauseCalled.Task;
        Assert.Single(harness.Events<AiTrainingPausedEvent>(), evt => evt.TrainingJobId == jobId);
        Assert.Contains(harness.Events<AiBackgroundJobStatusChangedEvent>(), evt => evt.TrainingJobId == jobId && evt.PreviousState == AiJobStates.Running && evt.State == AiJobStates.Paused);

        var pauseAgain = await harness.InvokeFailAsync(CapabilityIds.TrainingControl, new { jobId, action = "pause" }, AiErrorCodes.JobNotActive);
        Assert.Contains("cannot be paused", pauseAgain.Error);

        var resumed = await harness.InvokeOkAsync(CapabilityIds.TrainingControl, new { jobId, action = "resume" });
        Assert.Equal(AiJobStates.Running, resumed["status"]!.GetValue<string>());
        await executor.ResumeCalled.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Single(harness.Events<AiTrainingResumedEvent>(), evt => evt.TrainingJobId == jobId);
        Assert.Contains(harness.Events<AiBackgroundJobStatusChangedEvent>(), evt => evt.TrainingJobId == jobId && evt.PreviousState == AiJobStates.Paused && evt.State == AiJobStates.Running);

        var cancelled = await harness.InvokeOkAsync(CapabilityIds.TrainingControl, new { jobId, action = "cancel" });
        Assert.Contains(cancelled["status"]!.GetValue<string>(), new[] { AiJobStates.Cancelling, AiJobStates.Cancelled });
        var terminal = await WaitForTerminalStatusAsync(harness, jobId);
        Assert.Equal(AiJobStates.Cancelled, terminal["status"]!.GetValue<string>());
        await executor.CancelCalled.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var job = terminal["job"]!;
        Assert.Null(job["failure"]);
        Assert.Null(job["result"]);
        Assert.Contains(job["warnings"]!.AsArray(), warning => warning!.GetValue<string>().Contains("cancelled", StringComparison.OrdinalIgnoreCase));
        var cancelEvent = await harness.WaitForEventAsync<AiBackgroundJobCancelledEvent>(evt => evt.TrainingJobId == jobId);
        Assert.Contains("cancelled", cancelEvent.Reason, StringComparison.OrdinalIgnoreCase);
        Assert.Single(harness.Events<AiBackgroundJobCancelledEvent>(), evt => evt.TrainingJobId == jobId);
        Assert.DoesNotContain(harness.Events<AiTrainingFailedEvent>(), evt => evt.TrainingJobId == jobId);
        Assert.DoesNotContain(harness.Events<AiTrainingCompletedEvent>(), evt => evt.TrainingJobId == jobId);
        Assert.Contains(harness.Events<AiBackgroundJobStatusChangedEvent>(), evt => evt.TrainingJobId == jobId && evt.State == AiJobStates.Cancelling);
        Assert.Contains(harness.Events<AiBackgroundJobStatusChangedEvent>(), evt => evt.TrainingJobId == jobId && evt.PreviousState == AiJobStates.Cancelling && evt.State == AiJobStates.Cancelled);

        var experiment = await harness.InvokeOkAsync(CapabilityIds.ExperimentGet, new { experimentId });
        Assert.Equal(AiExperimentStatuses.Cancelled, experiment["experiment"]!["status"]!.GetValue<string>());

        await harness.InvokeFailAsync(CapabilityIds.TrainingControl, new { jobId, action = "cancel" }, AiErrorCodes.JobNotActive);
        await harness.InvokeFailAsync(CapabilityIds.TrainingControl, new { jobId, action = "pause" }, AiErrorCodes.JobNotActive);

        // Executors that do not support pause/resume are reported explicitly, never assumed.
        var noPauseExecutor = new ControllableTrainingExecutor { Id = "test.no-pause", SupportsPause = false, SupportsResume = false };
        using var noPauseRegistration = harness.Registry.Register(noPauseExecutor, "test.trainer.plugin");
        var secondSubmit = await harness.InvokeOkAsync(CapabilityIds.TrainingSubmit, new { experimentId, executorId = "test.no-pause" });
        var secondJobId = secondSubmit["jobId"]!.GetValue<string>();
        await noPauseExecutor.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await AiTestHarness.WaitUntilAsync(async () =>
        {
            var status = await harness.InvokeOkAsync(CapabilityIds.TrainingStatus, new { jobId = secondJobId });
            return status["status"]!.GetValue<string>() == AiJobStates.Running;
        }, "second job to report running");

        var unsupported = await harness.InvokeFailAsync(CapabilityIds.TrainingControl, new { jobId = secondJobId, action = "pause" }, AiErrorCodes.PauseNotSupported);
        Assert.Contains("does not support pausing", unsupported.Error);
        var stillRunning = await harness.InvokeOkAsync(CapabilityIds.TrainingStatus, new { jobId = secondJobId });
        Assert.Equal(AiJobStates.Running, stillRunning["status"]!.GetValue<string>());
        Assert.False(stillRunning["job"]!["supportsPause"]!.GetValue<bool>());
        Assert.False(stillRunning["job"]!["supportsResume"]!.GetValue<bool>());
        Assert.DoesNotContain(harness.Events<AiTrainingPausedEvent>(), evt => evt.TrainingJobId == secondJobId);

        // An unsupported pause never leaves the job stuck; it can still finish normally.
        noPauseExecutor.Gate.TrySetResult();
        var secondTerminal = await WaitForTerminalStatusAsync(harness, secondJobId);
        Assert.Equal(AiJobStates.Succeeded, secondTerminal["status"]!.GetValue<string>());
        await harness.InvokeFailAsync(CapabilityIds.TrainingControl, new { jobId = secondJobId, action = "resume" }, AiErrorCodes.JobNotActive);
    }

    [Fact]
    public async Task Persisted_jobs_are_reported_honestly_after_host_stop()
    {
        await using var harness = AiTestHarness.Create();
        var project = (await harness.CreateProjectAsync())["project"]!;
        var projectId = project["id"]!.GetValue<string>();
        var experimentId = (await harness.CreateExperimentAsync())["experiment"]!["id"]!.GetValue<string>();

        var orphanedId = "job_orphaned";
        var orphanedDefinition = new AiTrainingJobDefinition
        {
            Id = orphanedId,
            ProjectId = projectId,
            ExperimentId = experimentId,
            ExecutorId = "test.vanished-trainer",
            OutputDirectory = $".aio-ai/runs/{orphanedId}",
            Hyperparameters = new Dictionary<string, JsonElement> { ["epochs"] = JsonSerializer.SerializeToElement(5, AioJson.Options) }
        };
        var orphanedSnapshot = new AiTrainingJobSnapshot
        {
            Definition = orphanedDefinition,
            State = AiJobStates.Running,
            QueuedAt = DateTimeOffset.UtcNow.AddMinutes(-5),
            StartedAt = DateTimeOffset.UtcNow.AddMinutes(-4),
            Progress = new AiJobProgress { Percent = 40, CurrentEpoch = 2, TotalEpochs = 5, Message = "epoch 2" }
        };
        var orphanedDirectory = Path.Combine(harness.RootPath, ".aio-ai", "runs", orphanedId);
        Directory.CreateDirectory(orphanedDirectory);
        await File.WriteAllTextAsync(Path.Combine(orphanedDirectory, "job.json"), JsonSerializer.Serialize(orphanedSnapshot, AioJson.IndentedOptions));
        await File.WriteAllTextAsync(Path.Combine(orphanedDirectory, "telemetry.jsonl"), string.Join("\n",
            JsonSerializer.Serialize(new AiTrainingTelemetry { Epoch = 1, TrainingLoss = 0.9, Step = 10 }, AioJson.Options),
            JsonSerializer.Serialize(new AiTrainingTelemetry { Epoch = 2, TrainingLoss = 0.6, Step = 20 }, AioJson.Options)) + "\n");

        var orphaned = await harness.InvokeOkAsync(CapabilityIds.TrainingStatus, new { jobId = orphanedId });
        Assert.Equal(AiJobStates.Interrupted, orphaned["status"]!.GetValue<string>());
        Assert.True(orphaned["terminal"]!.GetValue<bool>());
        var orphanedJob = orphaned["job"]!;
        Assert.Equal(AiJobStates.Interrupted, orphanedJob["state"]!.GetValue<string>());
        Assert.Equal(AiFailureCategories.HostRestart, orphanedJob["failure"]!["category"]!.GetValue<string>());
        Assert.Equal(AiJobStates.InterruptedErrorCode, orphanedJob["failure"]!["errorCode"]!.GetValue<string>());
        Assert.True(orphanedJob["failure"]!["retryable"]!.GetValue<bool>());
        Assert.NotEmpty(orphanedJob["failure"]!["suggestedActions"]!.AsArray());
        Assert.Equal(2, orphanedJob["latestTelemetry"]!["epoch"]!.GetValue<int>());

        var persisted = JsonSerializer.Deserialize<AiTrainingJobSnapshot>(
            await File.ReadAllTextAsync(Path.Combine(orphanedDirectory, "job.json")), AioJson.Options)!;
        Assert.Equal(AiJobStates.Interrupted, persisted.State);
        Assert.NotNull(persisted.CompletedAt);

        var secondRead = await harness.InvokeOkAsync(CapabilityIds.TrainingStatus, new { jobId = orphanedId });
        Assert.Equal(AiJobStates.Interrupted, secondRead["status"]!.GetValue<string>());
        await harness.InvokeFailAsync(CapabilityIds.TrainingControl, new { jobId = orphanedId, action = "cancel" }, AiErrorCodes.JobNotActive);

        // A terminal persisted job reloads and backfills its latest telemetry from the JSONL log.
        var finishedId = "job_finished";
        var finishedSnapshot = new AiTrainingJobSnapshot
        {
            Definition = orphanedDefinition with { Id = finishedId, OutputDirectory = $".aio-ai/runs/{finishedId}" },
            State = AiJobStates.Succeeded,
            QueuedAt = DateTimeOffset.UtcNow.AddMinutes(-10),
            StartedAt = DateTimeOffset.UtcNow.AddMinutes(-9),
            CompletedAt = DateTimeOffset.UtcNow.AddMinutes(-8),
            DurationMs = 60_000,
            Result = new AiTrainingJobResult { Success = true, Metrics = new Dictionary<string, double> { ["accuracy"] = 0.77 } }
        };
        var finishedDirectory = Path.Combine(harness.RootPath, ".aio-ai", "runs", finishedId);
        Directory.CreateDirectory(finishedDirectory);
        await File.WriteAllTextAsync(Path.Combine(finishedDirectory, "job.json"), JsonSerializer.Serialize(finishedSnapshot, AioJson.IndentedOptions));
        await File.WriteAllTextAsync(Path.Combine(finishedDirectory, "telemetry.jsonl"),
            JsonSerializer.Serialize(new AiTrainingTelemetry { Epoch = 3, TrainingLoss = 0.2, ValidationLoss = 0.25 }, AioJson.Options) + "\n");

        var finished = await harness.InvokeOkAsync(CapabilityIds.TrainingStatus, new { jobId = finishedId });
        Assert.Equal(AiJobStates.Succeeded, finished["status"]!.GetValue<string>());
        Assert.Equal(0.25, finished["job"]!["latestTelemetry"]!["validationLoss"]!.GetValue<double>(), 3);
        Assert.Equal(0.77, finished["job"]!["result"]!["metrics"]!["accuracy"]!.GetValue<double>(), 3);

        var listedInterrupted = await harness.InvokeOkAsync(CapabilityIds.TrainingList, new { state = AiJobStates.Interrupted });
        Assert.Equal(orphanedId, Assert.Single(listedInterrupted["jobs"]!.AsArray())!["jobId"]!.GetValue<string>());
        var listedRunning = await harness.InvokeOkAsync(CapabilityIds.TrainingList, new { state = AiJobStates.Running });
        Assert.Equal(0, listedRunning["count"]!.GetValue<int>());
        var allJobs = await harness.InvokeOkAsync(CapabilityIds.TrainingList, new { experimentId });
        Assert.Equal(2, allJobs["count"]!.GetValue<int>());
        Assert.All(allJobs["jobs"]!.AsArray(), job => Assert.True(job!["terminal"]!.GetValue<bool>()));
    }
}
