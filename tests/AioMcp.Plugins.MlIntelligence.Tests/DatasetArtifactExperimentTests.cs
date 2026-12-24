using AioMcp.MlIntelligence.Sdk.Abstractions;
using AioMcp.MlIntelligence.Sdk.Eventing;

namespace AioMcp.Plugins.MlIntelligence.Tests;

public sealed class DatasetArtifactExperimentTests
{
    [Fact]
    public async Task Dataset_provenance_status_workflow_and_events()
    {
        await using var harness = AiTestHarness.Create();
        await harness.CreateProjectAsync();

        var datasetInput = new
        {
            provider = "test-hub",
            resourceType = AiResourceTypes.Dataset,
            externalId = "customers-2024",
            version = "v1.2",
            title = "Customer churn dataset",
            location = "https://example.invalid/customers",
            access = new { requiresLicenseAcceptance = true, license = "CC-BY-4.0" },
            metadata = new { rows = 10000 }
        };

        var added = await harness.InvokeOkAsync(CapabilityIds.DatasetAdd, new
        {
            resource = datasetInput,
            role = AiDatasetRoles.Training,
            status = AiDatasetStatuses.Acquired,
            localPath = "data/customers.csv",
            splits = new[] { "train", "validation", "test" },
            notes = "Public churn dataset.",
            metadata = new { featureCount = 24 }
        });
        var dataset = added["dataset"]!;
        var datasetId = dataset["id"]!.GetValue<string>();
        Assert.StartsWith("ds_", datasetId);
        Assert.Equal(AiDatasetStatuses.Acquired, dataset["status"]!.GetValue<string>());
        Assert.Equal(AiDatasetRoles.Training, dataset["role"]!.GetValue<string>());
        Assert.Equal("customers-2024", dataset["resource"]!["externalId"]!.GetValue<string>());
        Assert.Equal("v1.2", dataset["resource"]!["version"]!.GetValue<string>());
        Assert.Equal("data/customers.csv", dataset["localPath"]!.GetValue<string>());
        Assert.Equal(3, dataset["splits"]!.AsArray().Count);

        var discovered = Assert.Single(harness.Events<AiDatasetDiscoveredEvent>());
        Assert.Equal(datasetId, discovered.DatasetId);
        Assert.Equal("customers-2024", discovered.Resource.ExternalId);
        Assert.Equal("aio.ml-intelligence", discovered.SourcePluginId);
        var acquired = Assert.Single(harness.Events<AiDatasetAcquiredEvent>());
        Assert.Equal(datasetId, acquired.DatasetId);
        Assert.Equal("data/customers.csv", acquired.LocalPath);

        // Duplicate provenance is rejected with the existing identifier; a new version is a new record.
        var duplicate = await harness.InvokeFailAsync(CapabilityIds.DatasetAdd, new { resource = datasetInput }, AiErrorCodes.DatasetAlreadyRegistered);
        Assert.Contains(datasetId, duplicate.Error);
        var secondVersion = await harness.InvokeOkAsync(CapabilityIds.DatasetAdd, new
        {
            resource = new
            {
                provider = "test-hub",
                resourceType = AiResourceTypes.Dataset,
                externalId = "customers-2024",
                version = "v1.3",
                title = "Customer churn dataset (revised)"
            },
            role = AiDatasetRoles.Validation
        });
        var secondId = secondVersion["dataset"]!["id"]!.GetValue<string>();
        Assert.NotEqual(datasetId, secondId);

        var preparing = await harness.InvokeOkAsync(CapabilityIds.DatasetStatusSet, new
        {
            datasetId,
            status = AiDatasetStatuses.Preparing,
            description = "Normalising columns and encoding categories."
        });
        Assert.Equal(AiDatasetStatuses.Preparing, preparing["dataset"]!["status"]!.GetValue<string>());
        Assert.Equal(AiDatasetStatuses.Acquired, preparing["previousStatus"]!.GetValue<string>());
        Assert.True(preparing["changed"]!.GetValue<bool>());
        var started = Assert.Single(harness.Events<AiDatasetPreprocessingStartedEvent>());
        Assert.Equal("Normalising columns and encoding categories.", started.Description);

        var prepared = await harness.InvokeOkAsync(CapabilityIds.DatasetStatusSet, new
        {
            datasetId,
            status = AiDatasetStatuses.Prepared,
            summary = "Cleaned 10k rows and wrote train/validation/test splits.",
            metadata = new { rows = 9800, droppedRows = 200 }
        });
        Assert.Equal(AiDatasetStatuses.Prepared, prepared["dataset"]!["status"]!.GetValue<string>());
        Assert.Equal(9800, prepared["dataset"]!["metadata"]!["rows"]!.GetValue<int>());
        Assert.Equal(24, prepared["dataset"]!["metadata"]!["featureCount"]!.GetValue<int>());
        var completed = Assert.Single(harness.Events<AiDatasetPreprocessingCompletedEvent>());
        Assert.Equal("Cleaned 10k rows and wrote train/validation/test splits.", completed.Summary);
        Assert.Equal(9800, completed.Metadata["rows"].GetInt32());

        var repeated = await harness.InvokeOkAsync(CapabilityIds.DatasetStatusSet, new { datasetId, status = AiDatasetStatuses.Prepared });
        Assert.False(repeated["changed"]!.GetValue<bool>());
        Assert.Contains(repeated["warnings"]!.AsArray(), warning => warning!.GetValue<string>().Contains("already in status", StringComparison.Ordinal));

        var listed = await harness.InvokeOkAsync(CapabilityIds.DatasetList, new { status = AiDatasetStatuses.Prepared });
        var listedDataset = Assert.Single(listed["datasets"]!.AsArray());
        Assert.Equal(datasetId, listedDataset!["id"]!.GetValue<string>());
        var byRole = await harness.InvokeOkAsync(CapabilityIds.DatasetList, new { role = AiDatasetRoles.Validation });
        Assert.Equal(secondId, Assert.Single(byRole["datasets"]!.AsArray())!["id"]!.GetValue<string>());

        await harness.InvokeFailAsync(CapabilityIds.DatasetAdd, new
        {
            resource = new { provider = "test-hub", resourceType = "dataset", externalId = "escape" },
            localPath = "../outside.csv"
        }, AiErrorCodes.InvalidArguments);
        await harness.InvokeFailAsync(CapabilityIds.DatasetStatusSet, new { datasetId = "ds_missing", status = AiDatasetStatuses.Acquired }, AiErrorCodes.DatasetNotFound);
        await harness.InvokeFailAsync(CapabilityIds.DatasetAdd, new
        {
            resource = new { provider = "test-hub", resourceType = "dataset", externalId = "bad-role" },
            role = "made-up-role"
        }, AiErrorCodes.InvalidArguments);

        Assert.True(File.Exists(Path.Combine(harness.RootPath, ".aio-ai", "datasets", "index.json")));
    }

    [Fact]
    public async Task Experiments_record_model_dataset_configuration_and_compare()
    {
        await using var harness = AiTestHarness.Create();
        await harness.CreateProjectAsync();

        var ds1 = (await harness.InvokeOkAsync(CapabilityIds.DatasetAdd, new
        {
            resource = new { provider = "test-hub", resourceType = "dataset", externalId = "train-data", version = "1.0" },
            role = AiDatasetRoles.Training
        }))["dataset"]!["id"]!.GetValue<string>();
        var ds2 = (await harness.InvokeOkAsync(CapabilityIds.DatasetAdd, new
        {
            resource = new { provider = "test-hub", resourceType = "dataset", externalId = "val-data", version = "1.0" },
            role = AiDatasetRoles.Validation
        }))["dataset"]!["id"]!.GetValue<string>();

        var experimentA = await harness.InvokeOkAsync(CapabilityIds.ExperimentCreate, new
        {
            name = "Baseline linear model",
            objective = "Establish a reproducible baseline.",
            model = new
            {
                id = "model_linear",
                name = "Linear baseline",
                type = AiModelTypes.ClassicalMl,
                architecture = "logistic regression on engineered features",
                dataFlow = "features -> linear layer -> sigmoid",
                estimatedParameters = 25L,
                components = new[]
                {
                    new { id = "features", name = "Feature encoder", kind = "input", description = "Standardises numeric features." },
                    new { id = "classifier", name = "Logistic head", kind = "head", description = "Outputs churn probability." }
                },
                configuration = new { regularisation = "l2" }
            },
            datasetIds = new[] { ds1, ds2 },
            hyperparameters = new { learningRate = 0.01, epochs = 20 },
            configuration = new { preprocessing = "standard-scaler" },
            seeds = new[] { 42, 43 },
            tags = new[] { "baseline", "tabular" }
        });

        var a = experimentA["experiment"]!;
        var expAId = a["id"]!.GetValue<string>();
        Assert.StartsWith("exp_", expAId);
        Assert.Equal("Baseline linear model", a["name"]!.GetValue<string>());
        Assert.Equal("model_linear", a["model"]!["id"]!.GetValue<string>());
        Assert.Equal(2, a["datasets"]!.AsArray().Count);
        Assert.Equal(ds1, a["datasets"]![0]!["datasetId"]!.GetValue<string>());
        Assert.Equal("0.01", a["hyperparameters"]!["learningRate"]!.ToString());
        Assert.Equal(2, a["seeds"]!.AsArray().Count);
        Assert.Equal("foundations", a["disciplineId"]!.GetValue<string>());
        Assert.Equal(AiExperimentStatuses.Created, a["status"]!.GetValue<string>());
        Assert.True(a["hardware"]!["cpu"]!["logicalCores"]!.GetValue<int>() >= 1);
        Assert.Equal(Environment.ProcessorCount, a["hardware"]!["cpu"]!["logicalCores"]!.GetValue<int>());

        var initialised = Assert.Single(harness.Events<AiModelInitialisedEvent>());
        Assert.Equal("model_linear", initialised.ModelId);
        Assert.Equal("logistic regression on engineered features", initialised.Architecture);
        Assert.Equal(expAId, initialised.ExperimentId);
        var createdEvent = Assert.Single(harness.Events<AiExperimentCreatedEvent>());
        Assert.Equal(expAId, createdEvent.ExperimentId);
        Assert.Equal("model_linear", createdEvent.ModelId);
        Assert.Equal(2, createdEvent.DatasetIds.Count);
        Assert.Equal("aio.ml-intelligence", createdEvent.SourcePluginId);

        // Experiment without a model or objective warns and records no model event.
        var experimentB = await harness.InvokeOkAsync(CapabilityIds.ExperimentCreate, new { name = "Unconfigured experiment" });
        var expBId = experimentB["experiment"]!["id"]!.GetValue<string>();
        Assert.Contains(experimentB["warnings"]!.AsArray(), warning => warning!.GetValue<string>().Contains("No objective", StringComparison.Ordinal));
        Assert.Null(experimentB["experiment"]!["model"]);
        Assert.Single(harness.Events<AiModelInitialisedEvent>());

        Assert.True(File.Exists(Path.Combine(harness.RootPath, ".aio-ai", "experiments", expAId + ".json")));

        var fetched = await harness.InvokeOkAsync(CapabilityIds.ExperimentGet, new { experimentId = expAId });
        Assert.Equal(expAId, fetched["experiment"]!["id"]!.GetValue<string>());
        Assert.Empty(fetched["jobs"]!.AsArray());
        Assert.Empty(fetched["artifacts"]!.AsArray());

        var listed = await harness.InvokeOkAsync(CapabilityIds.ExperimentList);
        Assert.Equal(2, listed["count"]!.GetValue<int>());
        var filtered = await harness.InvokeOkAsync(CapabilityIds.ExperimentList, new { tag = "baseline" });
        Assert.Equal(expAId, Assert.Single(filtered["experiments"]!.AsArray())!["id"]!.GetValue<string>());

        var compared = await harness.InvokeOkAsync(CapabilityIds.ExperimentCompare, new { experimentIds = new[] { expBId, expAId } });
        Assert.Equal(2, compared["count"]!.GetValue<int>());
        Assert.Equal(expBId, compared["experiments"]![0]!["experimentId"]!.GetValue<string>());
        Assert.Equal(expAId, compared["experiments"]![1]!["experimentId"]!.GetValue<string>());
        Assert.Equal("logistic regression on engineered features", compared["experiments"]![1]!["modelArchitecture"]!.GetValue<string>());
        Assert.Empty(compared["metricKeys"]!.AsArray());

        var allCompared = await harness.InvokeOkAsync(CapabilityIds.ExperimentCompare);
        Assert.Equal(2, allCompared["count"]!.GetValue<int>());

        // Validation failures are actionable.
        var missingDataset = await harness.InvokeFailAsync(CapabilityIds.ExperimentCreate, new { name = "Bad datasets", datasetIds = new[] { "ds_missing" } }, AiErrorCodes.DatasetNotFound);
        Assert.Contains("ds_missing", missingDataset.Error);
        var unknownDiscipline = await harness.InvokeFailAsync(CapabilityIds.ExperimentCreate, new { name = "Bad discipline", disciplineId = "quantum-ai" }, AiErrorCodes.DisciplineNotFound);
        Assert.Contains("ai.discipline.list", unknownDiscipline.Error);
        var badModel = await harness.InvokeFailAsync(CapabilityIds.ExperimentCreate, new { name = "Bad model", model = new { id = "m1" } }, AiErrorCodes.InvalidArguments);
        Assert.Contains("model", badModel.Error, StringComparison.OrdinalIgnoreCase);
        await harness.InvokeFailAsync(CapabilityIds.ExperimentGet, new { experimentId = "exp_missing" }, AiErrorCodes.ExperimentNotFound);
        await harness.InvokeFailAsync(CapabilityIds.ExperimentCompare, new { experimentIds = new[] { "exp_missing" } }, AiErrorCodes.ExperimentNotFound);
        await harness.InvokeFailAsync(CapabilityIds.ExperimentGet, new { experimentId = "../escape" }, AiErrorCodes.InvalidArguments);
    }

    [Fact]
    public async Task Artifacts_register_validate_filter_and_use_specialist_providers()
    {
        await using var harness = AiTestHarness.Create();
        await harness.CreateProjectAsync();
        var experimentId = (await harness.CreateExperimentAsync())["experiment"]!["id"]!.GetValue<string>();

        var artifactDirectory = Path.Combine(harness.RootPath, ".aio-ai", "artifacts");
        Directory.CreateDirectory(artifactDirectory);
        await File.WriteAllTextAsync(Path.Combine(artifactDirectory, "model.bin"), "1234567890");

        var registered = await harness.InvokeOkAsync(CapabilityIds.ArtifactRegister, new
        {
            kind = AiArtifactKinds.FinalModel,
            path = ".aio-ai/artifacts/model.bin",
            name = "Churn model",
            format = "raw",
            experimentId,
            notes = "Selected by validation loss.",
            metadata = new { epoch = 2 }
        });
        var artifact = registered["artifact"]!;
        var artifactId = artifact["id"]!.GetValue<string>();
        Assert.StartsWith("art_", artifactId);
        Assert.Equal("aio.ml-intelligence.local-artifacts", artifact["providerId"]!.GetValue<string>());
        Assert.Equal(10, artifact["sizeBytes"]!.GetValue<long>());
        Assert.False(artifact["isDirectory"]!.GetValue<bool>());
        Assert.Equal(".aio-ai/artifacts/model.bin", artifact["path"]!.GetValue<string>());
        Assert.Equal(experimentId, artifact["experimentId"]!.GetValue<string>());
        Assert.Equal(2, artifact["metadata"]!["epoch"]!.GetValue<int>());
        Assert.Contains(harness.Events<AiArtifactRegisteredEvent>(), evt => evt.Artifact.Id == artifactId && evt.ExperimentId == experimentId);

        var fetchedExperiment = await harness.InvokeOkAsync(CapabilityIds.ExperimentGet, new { experimentId });
        Assert.Contains(artifactId, fetchedExperiment["experiment"]!["artifactIds"]!.AsArray().Select(node => node!.GetValue<string>()));
        Assert.Equal(artifactId, Assert.Single(fetchedExperiment["artifacts"]!.AsArray())!["id"]!.GetValue<string>());

        var directoryArtifact = await harness.InvokeOkAsync(CapabilityIds.ArtifactRegister, new
        {
            kind = AiArtifactKinds.Checkpoint,
            path = ".aio-ai/checkpoints",
            name = "checkpoint bundle",
            experimentId
        });
        Assert.True(directoryArtifact["artifact"]!["isDirectory"]!.GetValue<bool>());
        Assert.Null(directoryArtifact["artifact"]!["sizeBytes"]);

        await File.WriteAllTextAsync(Path.Combine(artifactDirectory, "report.md"), "# report");
        var unlinked = await harness.InvokeOkAsync(CapabilityIds.ArtifactRegister, new
        {
            kind = AiArtifactKinds.EvaluationReport,
            path = ".aio-ai/artifacts/report.md"
        });

        var byExperiment = await harness.InvokeOkAsync(CapabilityIds.ArtifactList, new { experimentId });
        Assert.Equal(2, byExperiment["count"]!.GetValue<int>());
        var byKind = await harness.InvokeOkAsync(CapabilityIds.ArtifactList, new { kind = AiArtifactKinds.EvaluationReport });
        Assert.Equal(unlinked["artifact"]!["id"]!.GetValue<string>(), Assert.Single(byKind["artifacts"]!.AsArray())!["id"]!.GetValue<string>());

        var missingFile = await harness.InvokeFailAsync(CapabilityIds.ArtifactRegister, new { kind = AiArtifactKinds.FinalModel, path = ".aio-ai/artifacts/nope.bin" }, AiErrorCodes.ArtifactNotFound);
        Assert.Contains("does not exist", missingFile.Error);
        await harness.InvokeFailAsync(CapabilityIds.ArtifactRegister, new { kind = AiArtifactKinds.FinalModel, path = "../escape.bin" }, AiErrorCodes.InvalidArguments);
        await harness.InvokeFailAsync(CapabilityIds.ArtifactRegister, new { kind = AiArtifactKinds.FinalModel, path = ".aio-ai/artifacts/model.bin", experimentId = "exp_missing" }, AiErrorCodes.ExperimentNotFound);
        await harness.InvokeFailAsync(CapabilityIds.ArtifactRegister, new { kind = AiArtifactKinds.FinalModel, path = ".aio-ai/artifacts/model.bin", jobId = "job_missing" }, AiErrorCodes.JobNotFound);
        await harness.InvokeFailAsync(CapabilityIds.ArtifactRegister, new { kind = "", path = ".aio-ai/artifacts/model.bin" }, AiErrorCodes.InvalidArguments);

        // A specialist artifact provider handles its declared kinds.
        var provider = new FakeArtifactProvider();
        using var registration = harness.Registry.Register(provider, "test.artifact.plugin");
        await File.WriteAllTextAsync(Path.Combine(artifactDirectory, "special.bin"), "special");
        var special = await harness.InvokeOkAsync(CapabilityIds.ArtifactRegister, new
        {
            kind = "special-format",
            path = ".aio-ai/artifacts/special.bin",
            name = "Special artifact",
            experimentId
        });
        Assert.Equal("art_from_provider", special["artifact"]!["id"]!.GetValue<string>());
        Assert.Equal("test.artifact-provider", special["artifact"]!["providerId"]!.GetValue<string>());
        Assert.StartsWith("remote://special/", special["artifact"]!["path"]!.GetValue<string>());
        Assert.Equal(experimentId, special["artifact"]!["experimentId"]!.GetValue<string>());
        Assert.Equal("special-format", Assert.Single(provider.Requests).Registration.Kind);

        // Provider errors are translated with their stable code.
        var failing = new FakeArtifactProvider
        {
            Id = "test.failing-artifacts",
            ArtifactKinds = ["exploding-format"],
            Handler = (_, _) => throw new AiProviderException("The remote artifact store is offline.", "format_unavailable")
        };
        using var failingRegistration = harness.Registry.Register(failing, "test.artifact.plugin");
        var failure = await harness.InvokeFailAsync(CapabilityIds.ArtifactRegister, new { kind = "exploding-format", path = ".aio-ai/artifacts/special.bin" }, "format_unavailable");
        Assert.Contains("test.failing-artifacts", failure.Error);
        registration.Dispose();
        failingRegistration.Dispose();
    }

    [Fact]
    public async Task Evaluation_and_benchmark_providers_record_history_and_emit_events()
    {
        await using var harness = AiTestHarness.Create();
        await harness.CreateProjectAsync();
        var expA = (await harness.CreateExperimentAsync(name: "Experiment A"))["experiment"]!["id"]!.GetValue<string>();
        var expB = (await harness.CreateExperimentAsync(name: "Experiment B"))["experiment"]!["id"]!.GetValue<string>();

        var evaluator = new FakeEvaluationProvider
        {
            Handler = (_, _) => Task.FromResult(new AiEvaluationResult
            {
                Success = true,
                Metrics = new Dictionary<string, double> { ["accuracy"] = 0.91, ["f1"] = 0.88 },
                Summary = "Strong accuracy; recall is lower on the minority class.",
                Warnings = ["Small test set (n=20)."]
            })
        };
        var evaluator2 = new FakeEvaluationProvider
        {
            Id = "test.evaluator-secondary",
            Metrics = ["accuracy"],
            Handler = (_, _) => Task.FromResult(new AiEvaluationResult
            {
                Success = true,
                Metrics = new Dictionary<string, double> { ["accuracy"] = 0.80, ["f1"] = 0.75 },
                Summary = "Secondary evaluation."
            })
        };
        var benchmarker = new FakeBenchmarkProvider();
        using var evaluatorRegistration = harness.Registry.Register(evaluator, "test.eval.plugin");
        using var benchmarkRegistration = harness.Registry.Register(benchmarker, "test.eval.plugin");

        var evaluation = await harness.InvokeOkAsync(CapabilityIds.EvaluationRun, new
        {
            experimentId = expA,
            metrics = new[] { "accuracy", "f1" },
            parameters = new { threshold = 0.5 }
        });
        var evaluationResult = evaluation["evaluation"]!;
        Assert.StartsWith("eval_", evaluationResult["id"]!.GetValue<string>());
        Assert.Equal(expA, evaluationResult["experimentId"]!.GetValue<string>());
        Assert.Equal("test.evaluator", evaluationResult["providerId"]!.GetValue<string>());
        Assert.True(evaluationResult["success"]!.GetValue<bool>());
        Assert.Equal(0.91, evaluationResult["metrics"]!["accuracy"]!.GetValue<double>(), 3);
        Assert.Equal(AiExperimentStatuses.Evaluated, evaluation["experimentStatus"]!.GetValue<string>());
        Assert.Contains(evaluation["warnings"]!.AsArray(), warning => warning!.GetValue<string>() == "Small test set (n=20).");

        var evalStarted = Assert.Single(harness.Events<AiEvaluationStartedEvent>());
        Assert.Equal("test.evaluator", evalStarted.ProviderId);
        Assert.Equal(new[] { "accuracy", "f1" }, evalStarted.Metrics);
        var evalCompleted = Assert.Single(harness.Events<AiEvaluationCompletedEvent>());
        Assert.Equal(0.91, evalCompleted.Metrics["accuracy"], 3);
        Assert.Equal(expA, evalCompleted.ExperimentId);

        // With two matching providers, the caller must choose one explicitly.
        using var secondEvaluatorRegistration = harness.Registry.Register(evaluator2, "test.eval.plugin");
        var ambiguous = await harness.InvokeFailAsync(CapabilityIds.EvaluationRun, new { experimentId = expB }, AiErrorCodes.ProviderAmbiguous);
        Assert.Contains("test.evaluator", ambiguous.Error);
        Assert.Contains("test.evaluator-secondary", ambiguous.Error);

        var secondEvaluation = await harness.InvokeOkAsync(CapabilityIds.EvaluationRun, new { experimentId = expB, providerId = "test.evaluator-secondary" });
        Assert.Equal(0.80, secondEvaluation["evaluation"]!["metrics"]!["accuracy"]!.GetValue<double>(), 3);

        var benchmark = await harness.InvokeOkAsync(CapabilityIds.BenchmarkRun, new { experimentId = expA, benchmarks = new[] { "test-suite" } });
        Assert.StartsWith("bench_", benchmark["benchmark"]!["id"]!.GetValue<string>());
        Assert.Equal(0.72, benchmark["benchmark"]!["scores"]!["test-suite-score"]!.GetValue<double>(), 3);
        var benchCompleted = Assert.Single(harness.Events<AiBenchmarkCompletedEvent>());
        Assert.Equal(0.72, benchCompleted.Scores["test-suite-score"], 3);
        Assert.Single(harness.Events<AiBenchmarkStartedEvent>());

        // Evaluation failure is persisted as structured failure data and emits a failure event.
        var failingEvaluator = new FakeEvaluationProvider
        {
            Id = "test.failing-evaluator",
            Handler = (_, _) => throw new AiProviderException("Evaluation data could not be loaded.", "dataset_missing", retryable: true)
        };
        using var failingRegistration = harness.Registry.Register(failingEvaluator, "test.eval.plugin");
        var failedEvaluation = await harness.InvokeFailAsync(CapabilityIds.EvaluationRun, new { experimentId = expB, providerId = "test.failing-evaluator" }, AiErrorCodes.EvaluationFailed);
        Assert.True(failedEvaluation.Error!.Contains("Evaluation data could not be loaded.", StringComparison.Ordinal), failedEvaluation.Error);
        var evalFailedEvent = Assert.Single(harness.Events<AiEvaluationFailedEvent>());
        Assert.Equal("dataset_missing", evalFailedEvent.Failure.ErrorCode);
        Assert.True(evalFailedEvent.Failure.Retryable);
        Assert.NotEmpty(evalFailedEvent.Failure.SuggestedActions);

        var failedBenchmarker = new FakeBenchmarkProvider
        {
            Id = "test.failing-benchmarker",
            Handler = (_, _) => throw new AiProviderException("Benchmark timed out.", "bench_timeout")
        };
        using var failingBenchmarkRegistration = harness.Registry.Register(failedBenchmarker, "test.eval.plugin");
        await harness.InvokeFailAsync(CapabilityIds.BenchmarkRun, new { experimentId = expA, providerId = "test.failing-benchmarker" }, AiErrorCodes.BenchmarkFailed);
        var benchFailedEvent = Assert.Single(harness.Events<AiBenchmarkFailedEvent>());
        Assert.Equal("bench_timeout", benchFailedEvent.Failure.ErrorCode);
        await harness.InvokeFailAsync(CapabilityIds.BenchmarkRun, new { experimentId = expA }, AiErrorCodes.ProviderAmbiguous);

        // Comparison exposes evaluation and benchmark metrics across experiments.
        var compared = await harness.InvokeOkAsync(CapabilityIds.ExperimentCompare, new { experimentIds = new[] { expA, expB } });
        var keys = compared["metricKeys"]!.AsArray().Select(node => node!.GetValue<string>()).ToList();
        Assert.Contains("accuracy", keys);
        Assert.Contains("f1", keys);
        Assert.Contains("test-suite-score", keys);
        var rowA = compared["experiments"]![0]!;
        Assert.Equal(0.91, rowA["evaluationMetrics"]!["accuracy"]!.GetValue<double>(), 3);
        Assert.Equal(0.72, rowA["benchmarkScores"]!["test-suite-score"]!.GetValue<double>(), 3);
        var rowB = compared["experiments"]![1]!;
        // Only successful evaluations contribute metrics; the failed evaluation is still recorded in history.
        Assert.Equal(new[] { "test.evaluator-secondary" }, rowB["evaluationMetricsByName"]!.AsArray().Select(node => node!["providerId"]!.GetValue<string>()));

        var experimentB = await harness.InvokeOkAsync(CapabilityIds.ExperimentGet, new { experimentId = expB });
        Assert.Equal("dataset_missing", experimentB["experiment"]!["failure"]!["errorCode"]!.GetValue<string>());
        Assert.Equal(2, experimentB["experiment"]!["evaluations"]!.AsArray().Count);
        Assert.Equal(AiExperimentStatuses.Evaluated, experimentB["experiment"]!["status"]!.GetValue<string>());

        var experimentA = await harness.InvokeOkAsync(CapabilityIds.ExperimentGet, new { experimentId = expA });
        Assert.Single(experimentA["experiment"]!["evaluations"]!.AsArray());
        Assert.Equal(2, experimentA["experiment"]!["benchmarks"]!.AsArray().Count);

        // Unregistered providers produce guidance to install a specialist plugin.
        harness.Registry.Unregister<IAiEvaluationProvider>("test.evaluator");
        harness.Registry.Unregister<IAiEvaluationProvider>("test.evaluator-secondary");
        harness.Registry.Unregister<IAiEvaluationProvider>("test.failing-evaluator");
        var noProvider = await harness.InvokeFailAsync(CapabilityIds.EvaluationRun, new { experimentId = expA }, AiErrorCodes.ProviderNotFound);
        Assert.Contains("specialist", noProvider.Error, StringComparison.OrdinalIgnoreCase);
    }
}
