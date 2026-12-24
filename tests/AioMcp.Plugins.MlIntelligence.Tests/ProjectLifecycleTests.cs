using AioMcp.MlIntelligence.Sdk.Abstractions;
using AioMcp.MlIntelligence.Sdk.Eventing;

namespace AioMcp.Plugins.MlIntelligence.Tests;

public sealed class ProjectLifecycleTests
{
    [Fact]
    public async Task Project_create_scaffolds_structure_lifecycle_and_emits_events()
    {
        await using var harness = AiTestHarness.Create();

        var created = await harness.CreateProjectAsync(name: "Churn Predictor", objective: "Predict customer churn with a 0.5 point recall improvement over the baseline.");
        var project = created["project"]!;
        var projectId = project["id"]!.GetValue<string>();
        Assert.StartsWith("proj_", projectId);
        Assert.Equal("Churn Predictor", project["name"]!.GetValue<string>());
        Assert.Equal("foundations", project["disciplineId"]!.GetValue<string>());
        Assert.Equal("foundations", project["templateId"]!.GetValue<string>());
        Assert.Equal(AiProjectStages.ProjectCreation, project["currentStageId"]!.GetValue<string>());
        Assert.Empty(project["completedStageIds"]!.AsArray());
        Assert.Equal(13, created["stages"]!.AsArray().Count);
        Assert.Equal(".", created["path"]!.GetValue<string>());
        Assert.Contains("README.md", created["createdFiles"]!.AsArray().Select(node => node!.GetValue<string>()));
        Assert.Contains("configuration/training.example.json", created["createdFiles"]!.AsArray().Select(node => node!.GetValue<string>()));
        Assert.NotEmpty(created["notes"]!.AsArray());
        Assert.NotEmpty(created["guidance"]!.AsArray());

        foreach (var relative in new[]
                 {
                     ".aio-ai/project.json", ".aio-ai/experiments", ".aio-ai/runs", ".aio-ai/artifacts", ".aio-ai/datasets",
                     ".aio-ai/checkpoints", ".aio-ai/telemetry", "src", "tests", "configuration", "README.md"
                 })
        {
            var full = Path.Combine(harness.RootPath, relative);
            Assert.True(File.Exists(full) || Directory.Exists(full), $"Expected scaffold entry '{relative}'.");
        }

        var readme = await File.ReadAllTextAsync(Path.Combine(harness.RootPath, "README.md"));
        Assert.Contains("Churn Predictor", readme);
        Assert.Contains("Predict customer churn", readme);
        Assert.Contains("Engineering principles", readme);

        var createdEvent = Assert.Single(harness.Events<AiProjectCreatedEvent>());
        Assert.Equal(projectId, createdEvent.ProjectId);
        Assert.Equal("Churn Predictor", createdEvent.ProjectName);
        Assert.Equal("foundations", createdEvent.DisciplineId);
        Assert.Equal(13, createdEvent.StageIds.Count);
        Assert.Equal("aio.ml-intelligence", createdEvent.SourcePluginId);

        var duplicate = await harness.InvokeFailAsync(CapabilityIds.ProjectCreate, new { name = "Duplicate" }, AiErrorCodes.ProjectAlreadyExists);
        Assert.Contains("already exists", duplicate.Error, StringComparison.OrdinalIgnoreCase);

        var fetched = await harness.InvokeOkAsync(CapabilityIds.ProjectGet);
        Assert.Equal("Churn Predictor", fetched["project"]!["name"]!.GetValue<string>());
        Assert.Equal(AiProjectStages.ProjectCreation, fetched["lifecycle"]!["currentStageId"]!.GetValue<string>());
        Assert.Equal(0, fetched["counts"]!["experiments"]!.GetValue<int>());

        // Advance the lifecycle, update metadata, add and complete a custom stage.
        var advanced = await harness.InvokeOkAsync(CapabilityIds.ProjectUpdate, new
        {
            completeStageId = AiProjectStages.ProjectCreation,
            description = "Customer churn prediction service.",
            tags = new[] { "tabular", "baseline" },
            addCustomStages = new[]
            {
                new { id = "baseline-check", name = "Baseline check", description = "Verify a trivial baseline before modelling.", order = 14 }
            }
        });
        Assert.Equal(AiProjectStages.Configuration, advanced["project"]!["currentStageId"]!.GetValue<string>());
        Assert.Contains(AiProjectStages.ProjectCreation, advanced["project"]!["completedStageIds"]!.AsArray().Select(node => node!.GetValue<string>()));
        Assert.Equal("Customer churn prediction service.", advanced["project"]!["description"]!.GetValue<string>());
        Assert.Contains(advanced["project"]!["customStages"]!.AsArray(), stage => stage!["id"]!.GetValue<string>() == "baseline-check");
        Assert.Contains("description", advanced["changedFields"]!.AsArray().Select(node => node!.GetValue<string>()));

        var moved = await harness.InvokeOkAsync(CapabilityIds.ProjectUpdate, new { currentStageId = "baseline-check" });
        Assert.Equal("baseline-check", moved["project"]!["currentStageId"]!.GetValue<string>());
        var completedCustom = await harness.InvokeOkAsync(CapabilityIds.ProjectUpdate, new { completeStageId = "baseline-check" });
        Assert.Contains("baseline-check", completedCustom["project"]!["completedStageIds"]!.AsArray().Select(node => node!.GetValue<string>()));
        Assert.NotEqual("baseline-check", completedCustom["project"]!["currentStageId"]!.GetValue<string>());

        var reopened = await harness.InvokeOkAsync(CapabilityIds.ProjectUpdate, new { reopenStageId = "baseline-check" });
        Assert.Equal("baseline-check", reopened["project"]!["currentStageId"]!.GetValue<string>());
        Assert.DoesNotContain("baseline-check", reopened["project"]!["completedStageIds"]!.AsArray().Select(node => node!.GetValue<string>()));

        // Stage changes and metadata updates are observable on the core event bus.
        var stageEvents = harness.Events<AiProjectStageChangedEvent>();
        Assert.True(stageEvents.Count >= 4);
        Assert.Contains(stageEvents, evt => evt.PreviousStageId == AiProjectStages.ProjectCreation && evt.CurrentStageId == AiProjectStages.Configuration);
        Assert.Contains(stageEvents, evt => evt.CurrentStageId == "baseline-check");
        Assert.True(harness.Events<AiProjectUpdatedEvent>().Count >= 4);

        // Telemetry file records published events as JSON lines.
        var telemetryLines = await File.ReadAllLinesAsync(Path.Combine(harness.RootPath, ".aio-ai", "telemetry", "events.jsonl"));
        Assert.Contains(telemetryLines, line => line.Contains("\"eventType\":\"ai.project.created\"", StringComparison.Ordinal));
        Assert.Contains(telemetryLines, line => line.Contains("\"eventType\":\"ai.project.stage.changed\"", StringComparison.Ordinal));
        Assert.Contains(harness.Events<AiCapabilityExecutedEvent>(), evt => evt.CapabilityId == CapabilityIds.ProjectCreate && evt.Succeeded);

        // Project listing discovers the project.
        var listed = await harness.InvokeOkAsync(CapabilityIds.ProjectList);
        var summary = Assert.Single(listed["projects"]!.AsArray());
        Assert.Equal(projectId, summary!["id"]!.GetValue<string>());
        Assert.Equal(".", summary["path"]!.GetValue<string>());
    }

    [Fact]
    public async Task Sub_plugin_can_register_discipline_template_provider_and_observability()
    {
        await using var harness = AiTestHarness.Create();
        const string owner = "test.vision.plugin";
        var discipline = new TestDiscipline();
        var provider = new TestProjectProvider();
        var template = new TestProjectTemplate();
        var observer = new RecordingObservabilityProvider();
        var registrations = new[]
        {
            harness.Registry.Register(discipline, owner),
            harness.Registry.Register(provider, owner),
            harness.Registry.Register(template, owner),
            harness.Registry.Register(observer, owner)
        };

        var disciplines = await harness.InvokeOkAsync(CapabilityIds.DisciplineList);
        var vision = Assert.Single(disciplines["disciplines"]!.AsArray(), item => item!["id"]!.GetValue<string>() == "test-vision");
        Assert.Equal("specialist", vision!["source"]!.GetValue<string>());
        Assert.Contains("test.vision.classify", vision["capabilities"]!.AsArray().Select(node => node!.GetValue<string>()));
        Assert.Contains("test-vision-template", vision["templates"]!.AsArray().Select(node => node!.GetValue<string>()));
        Assert.Contains(disciplines["disciplines"]!.AsArray(), item => item!["id"]!.GetValue<string>() == "foundations");

        var templates = await harness.InvokeOkAsync(CapabilityIds.ExtensionList, new { kind = AiExtensionKinds.ProjectTemplate });
        var templateEntries = templates["extensions"]!.AsArray();
        Assert.Contains(templateEntries, item => item!["id"]!.GetValue<string>() == "test-vision-template" && item!["ownerPluginId"]!.GetValue<string>() == owner);
        var foundationEntry = Assert.Single(templateEntries, item => item!["id"]!.GetValue<string>() == "foundations");
        Assert.True(foundationEntry!["builtIn"]!.GetValue<bool>());
        Assert.Contains(foundationEntry["details"]!["parameters"]!.AsArray(), parameter => parameter!["name"]!.GetValue<string>() == "sampleConfig");

        var executors = await harness.InvokeOkAsync(CapabilityIds.ExtensionList, new { kind = AiExtensionKinds.TrainingExecutor });
        Assert.Equal(0, executors["count"]!.GetValue<int>());
        var all = await harness.InvokeOkAsync(CapabilityIds.ExtensionList);
        Assert.Contains(all["extensions"]!.AsArray(), item => item!["kind"]!.GetValue<string>() == AiExtensionKinds.Discipline && item!["id"]!.GetValue<string>() == "test-vision");

        // The template requires the 'datasetName' parameter.
        var missingParameter = await harness.InvokeFailAsync(CapabilityIds.ProjectCreate, new
        {
            name = "Image classifier",
            objective = "Classify product photos into 5 categories.",
            disciplineId = "test-vision",
            templateId = "test-vision-template",
            path = "vision-project"
        }, AiErrorCodes.InvalidArguments);
        Assert.Contains("datasetName", missingParameter.Error);

        var created = await harness.InvokeOkAsync(CapabilityIds.ProjectCreate, new
        {
            name = "Image classifier",
            objective = "Classify product photos into 5 categories.",
            disciplineId = "test-vision",
            templateId = "test-vision-template",
            path = "vision-project",
            parameters = new Dictionary<string, string> { ["datasetName"] = "products-v1" }
        });

        Assert.Equal(1, template.PlanCalls);
        var project = created["project"]!;
        Assert.Equal("test-vision", project["disciplineId"]!.GetValue<string>());
        Assert.Equal("test-vision-template", project["templateId"]!.GetValue<string>());
        Assert.Contains(project["customStages"]!.AsArray(), stage => stage!["id"]!.GetValue<string>() == "vision-data-audit");
        Assert.Equal("tiny-cnn", project["metadata"]!["configuration"]!["backbone"]!.GetValue<string>());
        Assert.Equal("small", project["metadata"]!["configuration"]!["templateModelSize"]!.GetValue<string>());
        Assert.Contains("src/vision_model.py", created["createdFiles"]!.AsArray().Select(node => node!.GetValue<string>()));
        Assert.Contains(created["notes"]!.AsArray(), note => note!.GetValue<string>().Contains("Test provider validated", StringComparison.Ordinal));
        Assert.Contains("Test vision template applied.", created["notes"]!.AsArray().Select(node => node!.GetValue<string>()));
        Assert.True(File.Exists(Path.Combine(harness.RootPath, "vision-project", "src", "vision_model.py")));
        Assert.True(Directory.Exists(Path.Combine(harness.RootPath, "vision-project", "vision", "data")));
        var configJson = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(harness.RootPath, "vision-project", "configuration", "vision.json")));
        Assert.Equal("products-v1", configJson!["dataset"]!.GetValue<string>());

        // Specialists' event observations include the project creation through the shared bus.
        Assert.Contains(observer.Observed, evt => evt is AiProjectCreatedEvent);
        Assert.Contains(harness.Events<AiProjectCreatedEvent>(), evt => evt.DisciplineId == "test-vision");

        // Project provider validation rejects projects without an objective before writing anything.
        var invalid = await harness.InvokeFailAsync(CapabilityIds.ProjectCreate, new
        {
            name = "Invalid vision project",
            objective = "",
            disciplineId = "test-vision",
            templateId = "test-vision-template",
            path = "invalid-vision",
            parameters = new Dictionary<string, string> { ["datasetName"] = "x" }
        }, AiErrorCodes.ValidationFailed);
        Assert.Contains("requires an explicit objective", invalid.Error);
        Assert.False(File.Exists(Path.Combine(harness.RootPath, "invalid-vision", ".aio-ai", "project.json")));

        // Duplicate ids are rejected and lifecycle cleanup removes all contributions of the owner.
        var duplicate = Assert.Throws<InvalidOperationException>(() => harness.Registry.Register(new TestDiscipline(), "other.plugin"));
        Assert.Contains("test-vision", duplicate.Message);
        Assert.Equal(4, harness.Registry.UnregisterAll(owner));
        Assert.All(registrations, registration => registration.Dispose());
        var afterRemoval = await harness.InvokeOkAsync(CapabilityIds.DisciplineList);
        Assert.DoesNotContain(afterRemoval["disciplines"]!.AsArray(), item => item!["id"]!.GetValue<string>() == "test-vision");
        await harness.InvokeFailAsync(CapabilityIds.ProjectCreate, new
        {
            name = "Gone discipline",
            disciplineId = "test-vision",
            path = "gone"
        }, AiErrorCodes.DisciplineNotFound);
    }

    [Fact]
    public async Task Project_create_keeps_existing_files_and_reports_them()
    {
        await using var harness = AiTestHarness.Create();
        var existingDirectory = Path.Combine(harness.RootPath, "existing");
        Directory.CreateDirectory(existingDirectory);
        await File.WriteAllTextAsync(Path.Combine(existingDirectory, "README.md"), "# My existing README\n");

        var created = await harness.CreateProjectAsync(path: "existing", name: "Existing Workspace Project");
        Assert.Contains("README.md", created["skippedFiles"]!.AsArray().Select(node => node!.GetValue<string>()));
        Assert.DoesNotContain("README.md", created["createdFiles"]!.AsArray().Select(node => node!.GetValue<string>()));
        Assert.Contains(created["warnings"]!.AsArray(), warning => warning!.GetValue<string>().Contains("Kept existing file 'README.md'", StringComparison.Ordinal));
        Assert.Equal("# My existing README\n", await File.ReadAllTextAsync(Path.Combine(existingDirectory, "README.md")));
        Assert.True(File.Exists(Path.Combine(existingDirectory, ".aio-ai", "project.json")));
    }

    [Fact]
    public async Task Project_operations_return_structured_failures_for_bad_paths_and_arguments()
    {
        await using var harness = AiTestHarness.Create();

        var outside = await harness.InvokeAsync(CapabilityIds.ProjectCreate, new { name = "Escape", path = "../outside" });
        Assert.False(outside.Success);
        Assert.Equal(AiErrorCodes.PathOutsideProject, outside.ErrorCode);

        var absolute = await harness.InvokeAsync(CapabilityIds.ProjectCreate, new { name = "Absolute", path = "/tmp/definitely-outside" });
        Assert.False(absolute.Success);
        Assert.Equal(AiErrorCodes.PathOutsideProject, absolute.ErrorCode);

        var missingName = await harness.InvokeFailAsync(CapabilityIds.ProjectCreate, new { objective = "No name" }, AiErrorCodes.InvalidArguments);
        Assert.Contains("name", missingName.Error);

        var missingProject = await harness.InvokeFailAsync(CapabilityIds.ProjectGet, new { projectPath = "does-not-exist" }, AiErrorCodes.ProjectNotFound);
        Assert.Contains("ai.project.create", missingProject.Error);

        var unknownDiscipline = await harness.InvokeFailAsync(CapabilityIds.ProjectCreate, new { name = "LLM project", disciplineId = "llm", path = "llm" }, AiErrorCodes.DisciplineNotFound);
        Assert.Contains("ai.discipline.list", unknownDiscipline.Error);

        await harness.CreateProjectAsync();

        var badStatus = await harness.InvokeFailAsync(CapabilityIds.ProjectUpdate, new { status = "paused" }, AiErrorCodes.InvalidArguments);
        Assert.Contains("active", badStatus.Error);

        var badStage = await harness.InvokeFailAsync(CapabilityIds.ProjectUpdate, new { currentStageId = "not-a-stage" }, AiErrorCodes.InvalidArguments);
        Assert.Contains("Known stages", badStage.Error);

        var conflictingStageArgs = await harness.InvokeFailAsync(CapabilityIds.ProjectUpdate, new { currentStageId = "configuration", completeStageId = "configuration" }, AiErrorCodes.InvalidArguments);
        Assert.Contains("at most one", conflictingStageArgs.Error);

        var duplicateDefaultStage = await harness.InvokeFailAsync(CapabilityIds.ProjectUpdate, new
        {
            addCustomStages = new[] { new { id = "training", name = "Duplicate training stage" } }
        }, AiErrorCodes.InvalidArguments);
        Assert.Contains("already defined", duplicateDefaultStage.Error);

        var badCustomStageId = await harness.InvokeFailAsync(CapabilityIds.ProjectUpdate, new
        {
            addCustomStages = new[] { new { id = "Bad Stage!", name = "Bad" } }
        }, AiErrorCodes.InvalidArguments);
        Assert.Contains("invalid", badCustomStageId.Error);

        var unchanged = await harness.InvokeOkAsync(CapabilityIds.ProjectUpdate, new { });
        Assert.Contains("No project fields changed.", unchanged["warnings"]!.AsArray().Select(node => node!.GetValue<string>()));
    }

    [Fact]
    public async Task Failing_event_subscribers_do_not_break_capabilities_or_observers()
    {
        await using var harness = AiTestHarness.Create();
        var observer = new RecordingObservabilityProvider();
        harness.Registry.Register(observer, "test.observer");
        harness.Subscribe<AiProjectCreatedEvent>(_ => throw new InvalidOperationException("Subscriber exploded."));

        var created = await harness.CreateProjectAsync();
        Assert.StartsWith("proj_", created["project"]!["id"]!.GetValue<string>());

        Assert.Contains(harness.Logger.Lines, line => line.Contains("subscriber failures", StringComparison.OrdinalIgnoreCase) && line.Contains("Subscriber exploded.", StringComparison.Ordinal));
        Assert.Contains(observer.Observed, evt => evt is AiProjectCreatedEvent);

        var executed = harness.Events<AiCapabilityExecutedEvent>();
        Assert.Contains(executed, evt => evt.CapabilityId == CapabilityIds.ProjectCreate && evt.Succeeded && evt.ErrorCode is null);
        Assert.All(executed, evt => Assert.Equal("aio.ml-intelligence", evt.SourcePluginId));
    }
}
