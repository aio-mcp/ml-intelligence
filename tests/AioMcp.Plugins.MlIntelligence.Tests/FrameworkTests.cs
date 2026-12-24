using AioMcp.MlIntelligence.Sdk.Abstractions;

namespace AioMcp.Plugins.MlIntelligence.Tests;

public sealed class FrameworkTests
{
    [Fact]
    public async Task Framework_registration_and_listing_drive_user_choice()
    {
        await using var harness = AiTestHarness.Create();
        await harness.CreateProjectAsync(name: "Pre-framework project");

        // Nothing hardcodes a framework: with no vendor plugins installed the list is empty and guidance says so.
        var empty = await harness.InvokeOkAsync(CapabilityIds.FrameworkList);
        Assert.Equal(0, empty["count"]!.GetValue<int>());
        Assert.Empty(empty["frameworks"]!.AsArray());
        Assert.Contains(empty["guidance"]!.AsArray(), item => item!.GetValue<string>().Contains("No AI frameworks are registered", StringComparison.Ordinal));
        Assert.Contains(empty["guidance"]!.AsArray(), item => item!.GetValue<string>().Contains("framework-agnostic", StringComparison.Ordinal));

        var pytorch = new TestFramework();
        var onnx = new TestFramework
        {
            Id = "onnx",
            Name = "ONNX Runtime",
            Description = "Cross-platform inference runtime for ONNX models (test double).",
            Version = "1.20.0",
            Categories = ["inference"],
            LanguageBindings = ["python", "csharp", "cpp"],
            SupportedAcceleratorBackends = ["cpu", "cuda"],
            SupportsTraining = false,
            SupportsInference = true,
            Skills = ["test-onnx-guide"],
            Capabilities = ["test.onnx.infer"]
        };
        var vendorFramework = new TestFramework
        {
            Id = "acme-neural-engine",
            Name = "Acme Neural Engine",
            Description = "Proprietary vendor framework registered by an independent vendor plugin.",
            Version = "3.1.0",
            Disciplines = ["foundations"],
            Categories = ["deep-learning", "training", "inference"],
            LanguageBindings = ["csharp"],
            SupportedAcceleratorBackends = ["cpu", "acme-npu"],
            Skills = ["test-acme-guide"],
            Capabilities = ["test.acme.run"]
        };
        var visionFramework = new TestFramework
        {
            Id = "vision-framework",
            Name = "Vision Framework",
            Description = "Vision-only framework (test double).",
            Disciplines = ["test-vision"],
            Categories = ["vision", "training"],
            LanguageBindings = ["python"],
            SupportedAcceleratorBackends = ["cuda"],
            Skills = ["test-vision-framework-guide"],
            Capabilities = ["test.vision-framework.train"]
        };

        using var pytorchRegistration = harness.Registry.Register(pytorch, "test.vendor.plugin");
        using var onnxRegistration = harness.Registry.Register(onnx, "test.vendor.plugin");
        using var vendorRegistration = harness.Registry.Register(vendorFramework, "acme.vendor.plugin");
        using var visionRegistration = harness.Registry.Register(visionFramework, "test.vision.vendor");

        var listed = await harness.InvokeOkAsync(CapabilityIds.FrameworkList);
        Assert.Equal(4, listed["count"]!.GetValue<int>());
        Assert.Equal("test.vendor.plugin", listed["owners"]!["pytorch"]!.GetValue<string>());
        Assert.Equal("acme.vendor.plugin", listed["owners"]!["acme-neural-engine"]!.GetValue<string>());
        Assert.Contains(listed["guidance"]!.AsArray(), item => item!.GetValue<string>().Contains("Ask the user which framework", StringComparison.Ordinal));

        var pytorchEntry = Assert.Single(listed["frameworks"]!.AsArray(), item => item!["id"]!.GetValue<string>() == "pytorch")!;
        Assert.Equal("PyTorch", pytorchEntry["name"]!.GetValue<string>());
        Assert.Equal("2.5.0", pytorchEntry["version"]!.GetValue<string>());
        Assert.True(pytorchEntry["supportsTraining"]!.GetValue<bool>());
        Assert.True(pytorchEntry["supportsInference"]!.GetValue<bool>());
        Assert.Contains("cuda", pytorchEntry["acceleratorBackends"]!.AsArray().Select(node => node!.GetValue<string>()));
        Assert.Contains("python", pytorchEntry["languageBindings"]!.AsArray().Select(node => node!.GetValue<string>()));
        Assert.Contains("test-pytorch-guide", pytorchEntry["skills"]!.AsArray().Select(node => node!.GetValue<string>()));
        Assert.Contains("test.pytorch.train", pytorchEntry["capabilities"]!.AsArray().Select(node => node!.GetValue<string>()));

        // Filters narrow the registered frameworks by discipline, capability and accelerator backend.
        var byDiscipline = await harness.InvokeOkAsync(CapabilityIds.FrameworkList, new { disciplineId = "foundations" });
        Assert.Equal(3, byDiscipline["count"]!.GetValue<int>());
        Assert.DoesNotContain(byDiscipline["frameworks"]!.AsArray(), item => item!["id"]!.GetValue<string>() == "vision-framework");
        var training = await harness.InvokeOkAsync(CapabilityIds.FrameworkList, new { requiresTraining = true });
        Assert.Equal(3, training["count"]!.GetValue<int>());
        var trainingOnlyForFoundation = await harness.InvokeOkAsync(CapabilityIds.FrameworkList, new { disciplineId = "foundations", requiresTraining = true, requiresInference = true });
        var compatibleIds = trainingOnlyForFoundation["frameworks"]!.AsArray().Select(node => node!["id"]!.GetValue<string>()).OrderBy(id => id).ToList();
        Assert.Equal(new[] { "acme-neural-engine", "pytorch" }, compatibleIds);
        var cuda = await harness.InvokeOkAsync(CapabilityIds.FrameworkList, new { acceleratorBackend = "cuda" });
        Assert.Equal(3, cuda["count"]!.GetValue<int>());
        var npu = await harness.InvokeOkAsync(CapabilityIds.FrameworkList, new { acceleratorBackend = "acme-npu" });
        Assert.Equal("acme-neural-engine", Assert.Single(npu["frameworks"]!.AsArray())!["id"]!.GetValue<string>());
        var noMatch = await harness.InvokeOkAsync(CapabilityIds.FrameworkList, new { acceleratorBackend = "tpu" });
        Assert.Equal(0, noMatch["count"]!.GetValue<int>());
        Assert.Contains(noMatch["guidance"]!.AsArray(), item => item!.GetValue<string>().Contains("framework-agnostic", StringComparison.Ordinal));

        // Disciplines surface compatible framework ids for routing.
        var disciplines = await harness.InvokeOkAsync(CapabilityIds.DisciplineList, new { id = "foundations" });
        var foundationFrameworks = disciplines["disciplines"]![0]!["frameworks"]!.AsArray().Select(node => node!.GetValue<string>()).ToList();
        Assert.Contains("pytorch", foundationFrameworks);
        Assert.Contains("onnx", foundationFrameworks);
        Assert.Contains("acme-neural-engine", foundationFrameworks);
        Assert.DoesNotContain("vision-framework", foundationFrameworks);

        // Generic extension listing exposes frameworks with their details and owner plugin.
        var extensions = await harness.InvokeOkAsync(CapabilityIds.ExtensionList, new { kind = AiExtensionKinds.Framework });
        Assert.Equal(4, extensions["count"]!.GetValue<int>());
        var extensionEntry = Assert.Single(extensions["extensions"]!.AsArray(), item => item!["id"]!.GetValue<string>() == "onnx")!;
        Assert.Equal("framework", extensionEntry["kind"]!.GetValue<string>());
        Assert.Equal("test.vendor.plugin", extensionEntry["ownerPluginId"]!.GetValue<string>());
        Assert.False(extensionEntry["details"]!["supportsTraining"]!.GetValue<bool>());
        Assert.True(extensionEntry["details"]!["supportsInference"]!.GetValue<bool>());
        Assert.Contains("csharp", extensionEntry["details"]!["languageBindings"]!.AsArray().Select(node => node!.GetValue<string>()));

        Assert.Throws<InvalidOperationException>(() => harness.Registry.Register(new TestFramework(), "other.vendor"));
        Assert.True(harness.Registry.Unregister<IAiFramework>("onnx"));
        var afterUnregister = await harness.InvokeOkAsync(CapabilityIds.FrameworkList);
        Assert.Equal(3, afterUnregister["count"]!.GetValue<int>());
    }

    [Fact]
    public async Task Project_and_experiment_record_the_chosen_framework_and_propagate_it_to_templates_and_jobs()
    {
        await using var harness = AiTestHarness.Create();
        using var pytorchRegistration = harness.Registry.Register(new TestFramework(), "test.vendor.plugin");
        using var vendorRegistration = harness.Registry.Register(new TestFramework
        {
            Id = "acme-neural-engine",
            Name = "Acme Neural Engine",
            Description = "Proprietary vendor framework.",
            Disciplines = ["foundations"],
            Categories = ["training"],
            LanguageBindings = ["csharp"],
            SupportedAcceleratorBackends = ["cpu", "acme-npu"],
            Skills = ["test-acme-guide"],
            Capabilities = ["test.acme.run"]
        }, "acme.vendor.plugin");
        using var visionRegistration = harness.Registry.Register(new TestFramework
        {
            Id = "vision-framework",
            Name = "Vision Framework",
            Disciplines = ["test-vision"],
            Skills = ["test-vision-framework-guide"],
            Capabilities = ["test.vision-framework.train"]
        }, "test.vision.vendor");
        using var disciplineRegistration = harness.Registry.Register(new TestDiscipline(), "test.vision.plugin");

        // Without a frameworkId the project stays agnostic and the response prompts the model to ask the user.
        var agnostic = await harness.InvokeOkAsync(CapabilityIds.ProjectCreate, new
        {
            name = "Churn project",
            objective = "Predict churn.",
            path = "churn"
        });
        Assert.Null(agnostic["project"]!["frameworkId"]);
        Assert.Equal(new[] { "acme-neural-engine", "pytorch" }, agnostic["compatibleFrameworks"]!.AsArray().Select(node => node!.GetValue<string>()).OrderBy(id => id));
        Assert.Contains(agnostic["guidance"]!.AsArray(), item => item!.GetValue<string>().Contains("Ask the user which framework to use", StringComparison.Ordinal));
        var agnosticEvent = Assert.Single(harness.Events<AiProjectCreatedEvent>());
        Assert.Null(agnosticEvent.FrameworkId);

        // Recording the user's choice on the project.
        var updated = await harness.InvokeOkAsync(CapabilityIds.ProjectUpdate, new { projectPath = "churn", frameworkId = "acme-neural-engine" });
        Assert.Equal("acme-neural-engine", updated["project"]!["frameworkId"]!.GetValue<string>());
        Assert.Contains("frameworkId", updated["changedFields"]!.AsArray().Select(node => node!.GetValue<string>()));
        var fetched = await harness.InvokeOkAsync(CapabilityIds.ProjectGet, new { projectPath = "churn" });
        Assert.Equal("acme-neural-engine", fetched["project"]!["frameworkId"]!.GetValue<string>());

        var sameAgain = await harness.InvokeOkAsync(CapabilityIds.ProjectUpdate, new { projectPath = "churn", frameworkId = "acme-neural-engine" });
        Assert.Empty(sameAgain["changedFields"]!.AsArray());
        Assert.Contains("No project fields changed.", sameAgain["warnings"]!.AsArray().Select(node => node!.GetValue<string>()));

        var unknown = await harness.InvokeFailAsync(CapabilityIds.ProjectUpdate, new { projectPath = "churn", frameworkId = "cobol-ml" }, AiErrorCodes.FrameworkNotFound);
        Assert.Contains("Registered frameworks", unknown.Error);
        Assert.Contains("ai.framework.list", unknown.Error);
        var incompatible = await harness.InvokeFailAsync(CapabilityIds.ProjectUpdate, new { projectPath = "churn", frameworkId = "vision-framework" }, AiErrorCodes.FrameworkNotCompatible);
        Assert.Contains("foundations", incompatible.Error);
        Assert.Contains("Compatible frameworks", incompatible.Error);

        // Changing the discipline clears a framework that no longer fits instead of leaving a stale selection.
        var changedDiscipline = await harness.InvokeOkAsync(CapabilityIds.ProjectUpdate, new { projectPath = "churn", disciplineId = "test-vision" });
        Assert.Null(changedDiscipline["project"]!["frameworkId"]);
        Assert.Contains(changedDiscipline["warnings"]!.AsArray(), warning => warning!.GetValue<string>().Contains("Cleared framework 'acme-neural-engine'", StringComparison.Ordinal));
        Assert.Contains("frameworkId", changedDiscipline["changedFields"]!.AsArray().Select(node => node!.GetValue<string>()));
        var visionChosen = await harness.InvokeOkAsync(CapabilityIds.ProjectUpdate, new { projectPath = "churn", frameworkId = "vision-framework" });
        Assert.Equal("vision-framework", visionChosen["project"]!["frameworkId"]!.GetValue<string>());
        var rejected = await harness.InvokeFailAsync(CapabilityIds.ProjectUpdate, new { projectPath = "churn", frameworkId = "acme-neural-engine" }, AiErrorCodes.FrameworkNotCompatible);
        Assert.Contains("test-vision", rejected.Error);

        // Creating a project with a framework records it, guides explanation and passes it to the template.
        var explicitProject = await harness.InvokeOkAsync(CapabilityIds.ProjectCreate, new
        {
            name = "Vendor runtime project",
            objective = "Prototype on the vendor runtime.",
            path = "vendor-project",
            frameworkId = "acme-neural-engine"
        });
        Assert.Equal("acme-neural-engine", explicitProject["project"]!["frameworkId"]!.GetValue<string>());
        Assert.Contains(explicitProject["guidance"]!.AsArray(), item => item!.GetValue<string>().Contains("Acme Neural Engine", StringComparison.Ordinal));
        Assert.Contains(harness.Events<AiProjectCreatedEvent>(), evt => evt.FrameworkId == "acme-neural-engine");

        await harness.InvokeFailAsync(CapabilityIds.ProjectCreate, new { name = "Unknown runtime", path = "unknown-runtime", frameworkId = "cobol-ml" }, AiErrorCodes.FrameworkNotFound);
        Assert.False(File.Exists(Path.Combine(harness.RootPath, "unknown-runtime", ".aio-ai", "project.json")));

        // Specialist templates receive the chosen framework id so they can adapt their scaffold.
        var visionProvider = new TestProjectProvider();
        var visionTemplate = new TestProjectTemplate();
        using var providerRegistration = harness.Registry.Register(visionProvider, "test.vision.plugin");
        using var templateRegistration = harness.Registry.Register(visionTemplate, "test.vision.plugin");
        var visionProject = await harness.InvokeOkAsync(CapabilityIds.ProjectCreate, new
        {
            name = "Vision project",
            objective = "Classify images.",
            path = "vision-project",
            disciplineId = "test-vision",
            frameworkId = "vision-framework",
            templateId = "test-vision-template",
            parameters = new Dictionary<string, string> { ["datasetName"] = "products" }
        });
        Assert.Equal("vision-framework", visionProject["project"]!["frameworkId"]!.GetValue<string>());
        Assert.NotNull(visionTemplate.LastRequest);
        Assert.Equal("vision-framework", visionTemplate.LastRequest!.FrameworkId);

        // Experiments inherit the project's framework, may override it, and reject unknown/incompatible frameworks.
        var inherited = await harness.CreateExperimentAsync(projectPath: "vendor-project", name: "Inherited framework experiment");
        Assert.Equal("acme-neural-engine", inherited["experiment"]!["frameworkId"]!.GetValue<string>());
        Assert.Contains(harness.Events<AiExperimentCreatedEvent>(), evt => evt.ExperimentId == inherited["experiment"]!["id"]!.GetValue<string>() && evt.FrameworkId == "acme-neural-engine");

        var overridden = await harness.CreateExperimentAsync(projectPath: "vendor-project", name: "Overridden framework experiment", extra: new { frameworkId = "pytorch" });
        Assert.Equal("pytorch", overridden["experiment"]!["frameworkId"]!.GetValue<string>());
        Assert.Contains(harness.Events<AiExperimentCreatedEvent>(), evt => evt.ExperimentId == overridden["experiment"]!["id"]!.GetValue<string>() && evt.FrameworkId == "pytorch");
        await harness.InvokeFailAsync(CapabilityIds.ExperimentCreate, new { projectPath = "vendor-project", name = "Bad framework", frameworkId = "cobol-ml" }, AiErrorCodes.FrameworkNotFound);
        await harness.InvokeFailAsync(CapabilityIds.ExperimentCreate, new { projectPath = "vendor-project", name = "Incompatible framework", frameworkId = "vision-framework" }, AiErrorCodes.FrameworkNotCompatible);

        // Training job definitions carry the experiment's effective framework id to the executor.
        var executor = new ControllableTrainingExecutor { Disciplines = ["*"] };
        using var executorRegistration = harness.Registry.Register(executor, "test.trainer.plugin");
        var experimentId = overridden["experiment"]!["id"]!.GetValue<string>();
        var submitted = await harness.InvokeOkAsync(CapabilityIds.TrainingSubmit, new { projectPath = "vendor-project", experimentId });
        Assert.Equal("pytorch", submitted["frameworkId"]!.GetValue<string>());
        Assert.Equal("pytorch", submitted["job"]!["definition"]!["frameworkId"]!.GetValue<string>());
        await executor.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal("pytorch", executor.LastValidation!.Job.FrameworkId);
        executor.Gate.TrySetResult();
        var jobId = submitted["jobId"]!.GetValue<string>();
        await AiTestHarness.WaitUntilAsync(async () =>
        {
            var status = await harness.InvokeOkAsync(CapabilityIds.TrainingStatus, new { projectPath = "vendor-project", jobId });
            return status["terminal"]!.GetValue<bool>();
        }, "training job with framework id to finish");

        var inheritedExperimentId = inherited["experiment"]!["id"]!.GetValue<string>();
        var secondSubmit = await harness.InvokeOkAsync(CapabilityIds.TrainingSubmit, new { projectPath = "vendor-project", experimentId = inheritedExperimentId });
        Assert.Equal("acme-neural-engine", secondSubmit["frameworkId"]!.GetValue<string>());
        await executor.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal("acme-neural-engine", executor.LastValidation!.Job.FrameworkId);
    }
}
