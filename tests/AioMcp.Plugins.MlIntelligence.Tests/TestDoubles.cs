using System.Collections.Concurrent;
using AioMcp.MlIntelligence.Sdk.Abstractions;
using AioMcp.MlIntelligence.Sdk.Extensibility;
using AioMcp.MlIntelligence.Sdk.Models;

namespace AioMcp.Plugins.MlIntelligence.Tests;

internal sealed class TestDiscipline : IAiDiscipline
{
    public string Id { get; init; } = "test-vision";
    public string Name { get; init; } = "Test Vision Discipline";
    public string Description { get; init; } = "Test-only discipline registered by a simulated specialist sub-plugin.";
    public string Version { get; init; } = "1.0.0";
    public IReadOnlyList<string> Categories { get; init; } = ["ai.vision.test"];
    public IReadOnlyList<string> Skills { get; init; } = ["test-vision-skill"];
    public IReadOnlyList<string> Capabilities { get; init; } = ["test.vision.classify"];
    public IReadOnlyList<string> Tags { get; init; } = ["vision", "test"];
}

internal sealed class TestProjectProvider : IAiProjectProvider
{
    public string Id { get; init; } = "test.vision.projects";
    public string Name { get; init; } = "Test Vision Project Provider";
    public string Description { get; init; } = "Validates test vision projects and supplies defaults.";
    public string Version { get; init; } = "1.0.0";
    public IReadOnlyList<string> Disciplines { get; init; } = ["test-vision"];
    public bool RequireObjective { get; init; } = true;
    public IReadOnlyDictionary<string, JsonElement> Defaults { get; init; } = new Dictionary<string, JsonElement>
    {
        ["backbone"] = JsonSerializer.SerializeToElement("tiny-cnn", AioJson.Options),
        ["inputNormalisation"] = JsonSerializer.SerializeToElement("per-channel", AioJson.Options)
    };

    public AiProjectValidationResult Validate(AiProject project)
    {
        if (RequireObjective && string.IsNullOrWhiteSpace(project.Objective))
        {
            return AiProjectValidationResult.Invalid("A test-vision project requires an explicit objective.", "Test provider warning.");
        }

        return AiProjectValidationResult.Valid("Test provider validated the project.");
    }

    public IReadOnlyDictionary<string, JsonElement> GetDefaultConfiguration(string disciplineId) => Defaults;
}

internal sealed class TestProjectTemplate : IAiProjectTemplate
{
    public string Id { get; init; } = "test-vision-template";
    public string Name { get; init; } = "Test Vision Template";
    public string Description { get; init; } = "Scaffolds a minimal vision project for tests.";
    public string Version { get; init; } = "1.0.0";
    public string DisciplineId { get; init; } = "test-vision";

    public IReadOnlyList<AiTemplateParameter> Parameters { get; init; } =
    [
        new() { Name = "modelSize", Description = "Model size preset.", Required = false, DefaultValue = "small", Type = "string" },
        new() { Name = "datasetName", Description = "Dataset name.", Required = true, Type = "string" }
    ];

    public int PlanCalls;
    public AiProjectTemplateRequest? LastRequest { get; private set; }

    public AiProjectTemplatePlan Plan(AiProjectTemplateRequest request)
    {
        LastRequest = request;
        Interlocked.Increment(ref PlanCalls);
        return new AiProjectTemplatePlan
        {
            Directories = ["vision/data", "vision/models"],
            Files =
            [
                new AiTemplateFile { Path = "src/vision_model.py", Content = $"# model size: {request.Parameters.GetValueOrDefault("modelSize")}\n", Description = "Model placeholder" },
                new AiTemplateFile { Path = "configuration/vision.json", Content = JsonSerializer.Serialize(new { dataset = request.Parameters.GetValueOrDefault("datasetName"), modelSize = request.Parameters.GetValueOrDefault("modelSize") }, AioJson.IndentedOptions) + "\n" }
            ],
            Configuration = new Dictionary<string, JsonElement>
            {
                ["templateModelSize"] = JsonSerializer.SerializeToElement(request.Parameters.GetValueOrDefault("modelSize"), AioJson.Options)
            },
            Stages =
            [
                new AiProjectStageDefinition { Id = "vision-data-audit", Name = "Vision data audit", Description = "Audit image dataset quality.", Order = 14 }
            ],
            Notes = ["Test vision template applied."]
        };
    }
}

internal sealed class RecordingObservabilityProvider : IAiObservabilityProvider
{
    private readonly object _gate = new();
    private readonly List<IAioEvent> _observed = [];

    public string Id { get; init; } = "test.observability";
    public string Name => "Recording Observability Provider";
    public string Description => "Records observed events in memory for assertions.";
    public string Version => "1.0.0";

    public IReadOnlyList<IAioEvent> Observed
    {
        get { lock (_gate) { return _observed.ToList(); } }
    }

    public Task ObserveAsync(IAioEvent @event, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _observed.Add(@event);
        }

        return Task.CompletedTask;
    }
}

internal sealed class StubResourceProvider : IAiResourceProvider
{
    public string Id { get; init; } = "test.gpu-provider";
    public string Name => "Stub Resource Provider";
    public string Description => "Returns a configured snapshot or throws.";
    public string Version => "1.0.0";
    public IReadOnlyList<string> ResourceKinds { get; init; } = ["accelerator"];
    public AiResourceSnapshot? Snapshot { get; init; }
    public Exception? Exception { get; init; }

    public Task<AiResourceSnapshot> DiscoverAsync(AiResourceDiscoveryRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Exception is not null)
        {
            throw Exception;
        }

        return Task.FromResult(Snapshot ?? throw new InvalidOperationException("No snapshot configured."));
    }
}

internal sealed class StubDeploymentProvider : IAiDeploymentProvider
{
    public string Id { get; init; } = "test.cloud-deployer";
    public string Name => "Stub Deployment Provider";
    public string Description => "Test deployment provider that never provisions real infrastructure.";
    public string Version => "1.0.0";
    public IReadOnlyList<string> Targets { get; init; } = ["aws-sagemaker", "managed-ml"];

    public Task<AiDeploymentGuidance> AssessAsync(AiDeploymentAssessmentRequest request, CancellationToken cancellationToken) =>
        Task.FromResult(new AiDeploymentGuidance
        {
            ProviderId = Id,
            TargetKind = request.TargetKind,
            Summary = "Stub guidance.",
            Recommended = true
        });

    public Task<AiDeployment> DeployAsync(AiDeploymentRequest request, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Deployment execution is out of scope for the root container tests.");

    public Task<AiDeploymentStatus> GetStatusAsync(string deploymentId, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task CancelAsync(string deploymentId, CancellationToken cancellationToken) =>
        throw new NotSupportedException();
}

internal sealed class FakeEvaluationProvider : IAiEvaluationProvider
{
    public string Id { get; init; } = "test.evaluator";
    public string Name => "Fake Evaluation Provider";
    public string Description => "Configurable evaluation provider for tests.";
    public string Version => "1.0.0";
    public IReadOnlyList<string> Disciplines { get; init; } = ["*"];
    public IReadOnlyList<string> Metrics { get; init; } = ["accuracy", "f1"];
    public Func<AiEvaluationRequest, CancellationToken, Task<AiEvaluationResult>> Handler { get; init; } =
        (request, _) => Task.FromResult(new AiEvaluationResult
        {
            Success = true,
            Metrics = new Dictionary<string, double> { ["accuracy"] = 0.91, ["f1"] = 0.88 },
            Summary = "Strong accuracy on the held-out set; per-class recall varies."
        });

    public Task<AiEvaluationResult> EvaluateAsync(AiEvaluationRequest request, CancellationToken cancellationToken) => Handler(request, cancellationToken);
}

internal sealed class FakeBenchmarkProvider : IAiBenchmarkProvider
{
    public string Id { get; init; } = "test.benchmarker";
    public string Name => "Fake Benchmark Provider";
    public string Description => "Configurable benchmark provider for tests.";
    public string Version => "1.0.0";
    public IReadOnlyList<string> Disciplines { get; init; } = ["*"];
    public IReadOnlyList<string> Benchmarks { get; init; } = ["test-suite"];
    public Func<AiBenchmarkRequest, CancellationToken, Task<AiBenchmarkResult>> Handler { get; init; } =
        (_, _) => Task.FromResult(new AiBenchmarkResult
        {
            Success = true,
            Scores = new Dictionary<string, double> { ["test-suite-score"] = 0.72 },
            Summary = "Benchmark score recorded on the test suite."
        });

    public Task<AiBenchmarkResult> RunAsync(AiBenchmarkRequest request, CancellationToken cancellationToken) => Handler(request, cancellationToken);
}

internal sealed class FakeArtifactProvider : IAiModelArtifactProvider
{
    public string Id { get; init; } = "test.artifact-provider";
    public string Name => "Fake Artifact Provider";
    public string Description => "Registers special artifacts for tests.";
    public string Version => "1.0.0";
    public IReadOnlyList<string> ArtifactKinds { get; init; } = ["special-format"];
    public Func<AiArtifactRegistrationRequest, CancellationToken, Task<AiModelArtifact>>? Handler { get; init; }
    public List<AiArtifactRegistrationRequest> Requests { get; } = [];

    public Task<AiModelArtifact> RegisterAsync(AiArtifactRegistrationRequest request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        if (Handler is not null)
        {
            return Handler(request, cancellationToken);
        }

        return Task.FromResult(new AiModelArtifact
        {
            Id = "art_from_provider",
            ProjectId = request.ProjectId,
            ExperimentId = request.ExperimentId,
            TrainingJobId = request.TrainingJobId,
            Kind = request.Registration.Kind,
            Name = request.Registration.Name ?? "remote-special",
            Path = "remote://special/" + request.Registration.Path,
            Format = request.Registration.Format,
            ProviderId = Id,
            IsDirectory = false
        });
    }
}

internal sealed class PagedExternalApiProvider : IAiExternalApiProvider
{
    private readonly List<AiResourceReference> _items;

    public PagedExternalApiProvider(int count = 45, string mode = "cursor")
    {
        Mode = mode;
        _items = Enumerable.Range(0, count).Select(index => new AiResourceReference
        {
            Provider = Id,
            ResourceType = index % 3 == 0 ? AiResourceTypes.Model : AiResourceTypes.Dataset,
            ExternalId = $"item-{index:00}",
            Title = $"Synthetic {((index % 3 == 0) ? "model" : "dataset")} {index:00}",
            Description = $"Synthetic resource number {index}.",
            Location = $"https://example.invalid/items/{index:00}",
            Access = new AiAccessRequirement { License = index % 2 == 0 ? "mit" : "cc-by-4.0" },
            Metadata = new Dictionary<string, JsonElement> { ["index"] = JsonSerializer.SerializeToElement(index, AioJson.Options) }
        }).ToList();
    }

    public string Id { get; init; } = "test-hub";
    public string Name => "Synthetic Test Hub";
    public string Description => "Synthetic paginated external API provider used for tests.";
    public string Version => "1.0.0";
    public IReadOnlyList<string> ResourceTypes { get; init; } = [AiResourceTypes.Dataset, AiResourceTypes.Model];

    /// <summary>cursor, continuation, hasmore-no-tokens, or cursor-without-hasmore.</summary>
    public string Mode { get; set; }
    public Exception? SearchException { get; set; }
    public Exception? InspectException { get; set; }
    public int SearchCalls { get; private set; }
    public AiSearchRequest? LastRequest { get; private set; }

    public Task<AiSearchResponse> SearchAsync(AiSearchRequest request, CancellationToken cancellationToken)
    {
        SearchCalls++;
        LastRequest = request;
        if (SearchException is not null)
        {
            throw SearchException;
        }

        IEnumerable<AiResourceReference> query = _items;
        if (!string.IsNullOrWhiteSpace(request.ResourceType))
        {
            query = query.Where(item => string.Equals(item.ResourceType, request.ResourceType, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(request.Query))
        {
            var term = request.Query.Trim();
            query = query.Where(item =>
                item.ExternalId.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                (item.Title?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        if (request.Filters.TryGetValue("license", out var license))
        {
            query = query.Where(item => string.Equals(item.Access?.License, license, StringComparison.OrdinalIgnoreCase));
        }

        var filtered = query.ToList();
        filtered = string.Equals(request.SortBy, "id", StringComparison.OrdinalIgnoreCase) || request.SortBy is null
            ? filtered.OrderBy(item => item.ExternalId, StringComparer.Ordinal).ToList()
            : filtered.OrderBy(item => item.Title, StringComparer.Ordinal).ToList();
        if (string.Equals(request.SortDirection, AiSortDirections.Descending, StringComparison.OrdinalIgnoreCase))
        {
            filtered.Reverse();
        }

        var effectivePageSize = Math.Clamp(request.PageSize, 1, 100);
        var start = 0;
        if (RequestedOffset(request.Cursor) is int cursorStart)
        {
            start = cursorStart;
        }
        else if (request.ProviderContinuation.TryGetValue("pageToken", out var token) && RequestedOffset(token) is int tokenStart)
        {
            start = tokenStart;
        }

        var page = filtered.Skip(start).Take(effectivePageSize).ToList();
        var end = start + page.Count;
        var hasMore = end < filtered.Count;
        var nextCursor = hasMore ? $"offset:{end}" : null;
        var continuation = new Dictionary<string, string>();
        var pagination = new AiPaginationInfo
        {
            HasMore = hasMore,
            NextCursor = nextCursor,
            PageSize = effectivePageSize,
            TotalCount = filtered.Count,
            ProviderContinuation = continuation
        };

        switch (Mode)
        {
            case "continuation":
                pagination = pagination with
                {
                    HasMore = hasMore,
                    NextCursor = null,
                    ProviderContinuation = hasMore ? new Dictionary<string, string> { ["pageToken"] = $"tok:{end}" } : new Dictionary<string, string>()
                };
                break;
            case "cursor-without-hasmore":
                pagination = pagination with { HasMore = false, NextCursor = nextCursor };
                break;
            case "hasmore-no-tokens":
                pagination = pagination with { HasMore = true, NextCursor = null, ProviderContinuation = new Dictionary<string, string>() };
                break;
        }

        return Task.FromResult(new AiSearchResponse
        {
            ProviderId = Id,
            Results = page.Select((item, index) => new AiSearchResult { Resource = item, Score = 1.0 - index * 0.01 }).ToList(),
            Pagination = pagination,
            Metadata = new Dictionary<string, JsonElement> { ["appliedQuery"] = JsonSerializer.SerializeToElement(request.Query, AioJson.Options) }
        });
    }

    public Task<AiResourceDetails?> GetResourceAsync(AiResourceLookupRequest request, CancellationToken cancellationToken)
    {
        if (InspectException is not null)
        {
            throw InspectException;
        }

        var match = _items.FirstOrDefault(item => string.Equals(item.ExternalId, request.ExternalId, StringComparison.OrdinalIgnoreCase));
        return Task.FromResult<AiResourceDetails?>(match is null
            ? null
            : new AiResourceDetails
            {
                Resource = match,
                Description = match.Description,
                Tags = ["synthetic", match.ResourceType],
                Metadata = new Dictionary<string, JsonElement> { ["downloads"] = JsonSerializer.SerializeToElement(1234, AioJson.Options) }
            });
    }

    private static int? RequestedOffset(string? token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        var separator = token.LastIndexOf(':');
        if (separator >= 0 && int.TryParse(token[(separator + 1)..], out var offset) && offset >= 0)
        {
            return offset;
        }

        return null;
    }
}

internal sealed class TestFramework : IAiFramework
{
    public string Id { get; init; } = "pytorch";
    public string Name { get; init; } = "PyTorch";
    public string Description { get; init; } = "Open-source deep learning framework (test double).";
    public string Version { get; init; } = "2.5.0";
    public IReadOnlyList<string> Disciplines { get; init; } = ["*"];
    public IReadOnlyList<string> Categories { get; init; } = ["deep-learning", "training"];
    public IReadOnlyList<string> LanguageBindings { get; init; } = ["python"];
    public IReadOnlyList<string> SupportedAcceleratorBackends { get; init; } = ["cpu", "cuda", "mps"];
    public bool SupportsTraining { get; init; } = true;
    public bool SupportsInference { get; init; } = true;
    public IReadOnlyList<string> Skills { get; init; } = ["test-pytorch-guide"];
    public IReadOnlyList<string> Capabilities { get; init; } = ["test.pytorch.train"];
}

/// <summary>
/// Controllable training executor for lifecycle tests. The run reports 10% progress, then waits for
/// <see cref="Gate"/> before returning <see cref="ResultFactory"/>; cancellation is observed through
/// the token passed by the container.
/// </summary>
internal sealed class ControllableTrainingExecutor : IAiTrainingJobExecutor
{
    public string Id { get; init; } = "test.controllable";
    public string Name => "Controllable Test Trainer";
    public string Description => "Test training executor with a gate, validation hooks and configurable pause/resume support.";
    public string Version => "1.0.0";
    public IReadOnlyList<string> Disciplines { get; init; } = ["foundations"];
    public bool SupportsPause { get; init; } = true;
    public bool SupportsResume { get; init; } = true;
    public AiTrainingValidationResult ValidationResult { get; init; } = AiTrainingValidationResult.Valid();
    public Exception? ValidationException { get; init; }
    public Exception? StartException { get; set; }
    public Func<AiTrainingJobResult> ResultFactory { get; set; } = () => new AiTrainingJobResult
    {
        Success = true,
        Metrics = new Dictionary<string, double> { ["validationLoss"] = 0.25, ["accuracy"] = 0.9 },
        Summary = "Controllable run completed."
    };
    public Func<AiTrainingJobStartContext, CancellationToken, Task>? BeforeResult { get; set; }

    public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource ProgressReported { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Gate { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource PauseCalled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource ResumeCalled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource CancelCalled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public AiTrainingJobStartContext? LastContext { get; private set; }
    public AiTrainingJobValidationContext? LastValidation { get; private set; }
    public List<AiTrainingJobStartContext> Contexts { get; } = [];

    public AiTrainingValidationResult Validate(AiTrainingJobValidationContext context)
    {
        LastValidation = context;
        if (ValidationException is not null)
        {
            throw ValidationException;
        }

        return ValidationResult;
    }

    public Task<IAiTrainingJobRun> StartAsync(AiTrainingJobStartContext context, CancellationToken cancellationToken)
    {
        if (StartException is not null)
        {
            throw StartException;
        }

        LastContext = context;
        Contexts.Add(context);
        var completion = Task.Run(async () =>
        {
            await context.Sink.ReportProgressAsync(new AiJobProgress { Percent = 10, Message = "starting" }, CancellationToken.None);
            ProgressReported.TrySetResult();
            Started.TrySetResult();
            await Gate.Task.WaitAsync(cancellationToken);
            if (BeforeResult is not null)
            {
                await BeforeResult(context, cancellationToken);
            }

            return ResultFactory();
        }, cancellationToken);
        return Task.FromResult<IAiTrainingJobRun>(new Run(this, completion));
    }

    private sealed class Run(ControllableTrainingExecutor owner, Task<AiTrainingJobResult> completion) : IAiTrainingJobRun
    {
        public Task<AiTrainingJobResult> Completion => completion;
        public bool SupportsPause => owner.SupportsPause;
        public bool SupportsResume => owner.SupportsResume;

        public Task PauseAsync(CancellationToken cancellationToken)
        {
            owner.PauseCalled.TrySetResult();
            return Task.CompletedTask;
        }

        public Task ResumeAsync(CancellationToken cancellationToken)
        {
            owner.ResumeCalled.TrySetResult();
            return Task.CompletedTask;
        }

        public Task CancelAsync(CancellationToken cancellationToken)
        {
            owner.CancelCalled.TrySetResult();
            return Task.CompletedTask;
        }
    }
}

/// <summary>Training executor that reports progress, telemetry, a warning, a checkpoint and a final artifact.</summary>
internal sealed class RichTrainingExecutor : IAiTrainingJobExecutor
{
    public string Id { get; init; } = "test.rich";
    public string Name => "Rich Telemetry Test Trainer";
    public string Description => "Reports telemetry, checkpoints and artifacts through the sink.";
    public string Version => "1.0.0";
    public IReadOnlyList<string> Disciplines { get; init; } = ["foundations"];

    public AiTrainingValidationResult Validate(AiTrainingJobValidationContext context) =>
        AiTrainingValidationResult.Valid("Validation split is small; metrics may be noisy.");

    public Task<IAiTrainingJobRun> StartAsync(AiTrainingJobStartContext context, CancellationToken cancellationToken)
    {
        var completion = Task.Run(async () =>
        {
            await context.Sink.ReportProgressAsync(new AiJobProgress { Percent = 40, CurrentEpoch = 1, TotalEpochs = 2, Message = "epoch 1" }, CancellationToken.None);
            await context.Sink.ReportTelemetryAsync(new AiTrainingTelemetry
            {
                Epoch = 1,
                TotalEpochs = 2,
                Step = 10,
                TotalSteps = 20,
                TrainingLoss = 0.9,
                ValidationLoss = 0.8,
                LearningRate = 0.001,
                BatchSize = 32,
                ThroughputSamplesPerSecond = 120.5,
                DurationMs = 50,
                EstimatedRemainingSeconds = 10,
                Resources = new AiResourceUsage { CpuUtilizationPercent = 55, MemoryBytes = 1024 * 1024 },
                Metrics = new Dictionary<string, double> { ["perplexity"] = 2.46 }
            }, CancellationToken.None);
            await context.Sink.ReportTelemetryAsync(new AiTrainingTelemetry
            {
                Epoch = 2,
                TotalEpochs = 2,
                Step = 20,
                TotalSteps = 20,
                TrainingLoss = 0.4,
                ValidationLoss = 0.35,
                LearningRate = 0.0005,
                BatchSize = 32,
                ThroughputSamplesPerSecond = 125.0,
                DurationMs = 45,
                EstimatedRemainingSeconds = 0,
                Metrics = new Dictionary<string, double> { ["perplexity"] = 1.42, ["customMetric"] = 7.5 }
            }, CancellationToken.None);

            await context.Sink.ReportWarningAsync("Early stopping is not configured.", CancellationToken.None);

            var checkpointRelative = $".aio-ai/checkpoints/{context.Job.Id}-epoch1.bin";
            var checkpointFull = Path.Combine(context.ProjectRootPath, checkpointRelative);
            Directory.CreateDirectory(Path.GetDirectoryName(checkpointFull)!);
            await File.WriteAllTextAsync(checkpointFull, "checkpoint-bytes", CancellationToken.None);
            await context.Sink.ReportCheckpointAsync(new AiCheckpointInfo
            {
                Name = "epoch-1",
                Path = checkpointRelative,
                Epoch = 1,
                Step = 10,
                Format = "raw",
                Metrics = new Dictionary<string, double> { ["validationLoss"] = 0.8 }
            }, CancellationToken.None);

            var finalRelative = $".aio-ai/artifacts/{context.Job.Id}-final.bin";
            var finalFull = Path.Combine(context.ProjectRootPath, finalRelative);
            Directory.CreateDirectory(Path.GetDirectoryName(finalFull)!);
            await File.WriteAllTextAsync(finalFull, "model-bytes", CancellationToken.None);

            await context.Sink.ReportProgressAsync(new AiJobProgress { Percent = 100, CurrentEpoch = 2, TotalEpochs = 2, Message = "finished" }, CancellationToken.None);
            return new AiTrainingJobResult
            {
                Success = true,
                Metrics = new Dictionary<string, double> { ["validationLoss"] = 0.35, ["accuracy"] = 0.92 },
                Artifacts =
                [
                    new AiModelArtifactRegistration { Kind = AiArtifactKinds.FinalModel, Path = finalRelative, Name = "final model", Format = "raw" }
                ],
                Warnings = ["Checkpoint selection is pending final evaluation."],
                Summary = "Rich training run completed."
            };
        }, cancellationToken);
        return Task.FromResult<IAiTrainingJobRun>(new Run(completion));
    }

    private sealed class Run(Task<AiTrainingJobResult> completion) : IAiTrainingJobRun
    {
        public Task<AiTrainingJobResult> Completion => completion;
        public bool SupportsPause => false;
        public bool SupportsResume => false;
        public Task PauseAsync(CancellationToken cancellationToken) => Task.FromException(new NotSupportedException());
        public Task ResumeAsync(CancellationToken cancellationToken) => Task.FromException(new NotSupportedException());
        public Task CancelAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
