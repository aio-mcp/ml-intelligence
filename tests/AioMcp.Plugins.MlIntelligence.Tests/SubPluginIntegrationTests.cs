using AioMcp.MlIntelligence.Sdk.Abstractions;
using AIO.Sdk.Categories;
using AIO.Sdk.Skills;

namespace AioMcp.Plugins.MlIntelligence.Tests;

/// <summary>
/// Simulates a separately developed LLM sub-plugin that consumes the shared SDK. It contributes a
/// discipline, a vendor framework, a training executor, an AIO category, a capability and a skill.
/// </summary>
internal sealed class SimulatedLlmSubPlugin : IAioPlugin, IAioPluginLifecycle
{
    private readonly IAiExtensionRegistry _registry;
    private readonly List<IDisposable> _registrations = [];

    public SimulatedLlmSubPlugin(IAiExtensionRegistry registry)
    {
        _registry = registry;
    }

    public ControllableTrainingExecutor Executor { get; } = new()
    {
        Id = "sim.llm.trainer",
        Disciplines = ["llm"],
        SupportsPause = false,
        SupportsResume = false
    };

    public void Configure(IPluginBuilder builder)
    {
        builder
            .AddCategory(new TaskCategoryDescriptor
            {
                Id = "ai.llm.test",
                Name = "Simulated LLM Development",
                Description = "Test category contributed by a simulated LLM sub-plugin.",
                Tags = ["llm", "transformer", "test"],
                Capabilities = ["sim.llm.echo"],
                Skills = ["sim-llm-guide"]
            })
            .AddCapability(
                new CapabilityDescriptor
                {
                    Id = "sim.llm.echo",
                    Name = "Simulated LLM Echo",
                    Description = "Echoes text to prove a sub-plugin capability can be contributed alongside SDK registrations.",
                    Tags = ["llm", "test"],
                    Categories = ["ai.llm.test"],
                    Inputs = ["text"],
                    Outputs = ["text"],
                    Skills = ["sim-llm-guide"],
                    InputSchema = JsonNode.Parse("""{"type":"object","properties":{"text":{"type":"string"}}}""")
                },
                (invocation, _) => Task.FromResult(CapabilityResult.Ok(new { echoed = invocation.GetStringArgument("text") })))
            .AddSkill(new SkillDescriptor
            {
                Id = "sim-llm-guide",
                Name = "Simulated LLM Guide",
                Description = "How to use the simulated LLM sub-plugin.",
                Instructions = "# Simulated LLM Guide\n\nUse `sim.llm.echo` and submit training with executor `sim.llm.trainer`. Load specialist transformer skills from this plugin only when the task is LLM-specific.",
                RequiredCapabilities = ["sim.llm.echo"],
                Categories = ["ai.llm.test"],
                Examples = ["Echo text through the simulated LLM capability"],
                WorkflowGuidance = ["Load before using the simulated LLM capability or trainer."]
            });
    }

    public Task InitializeAsync(IPluginContext context, CancellationToken cancellationToken)
    {
        _registrations.Add(_registry.Register(new TestDiscipline
        {
            Id = "llm",
            Name = "Simulated LLM Discipline",
            Description = "Transformer LLM development (simulated sub-plugin).",
            Categories = ["ai.llm.test"],
            Skills = ["sim-llm-guide"],
            Capabilities = ["sim.llm.echo"],
            Tags = ["llm", "transformer"]
        }, context.PluginId));
        _registrations.Add(_registry.Register(new TestFramework
        {
            Id = "sim-pytorch",
            Name = "Simulated PyTorch",
            Description = "Vendor framework registered by the simulated LLM sub-plugin.",
            Disciplines = ["llm"],
            Categories = ["deep-learning", "training"],
            LanguageBindings = ["python"],
            SupportedAcceleratorBackends = ["cpu", "cuda"],
            Skills = ["sim-llm-guide"],
            Capabilities = ["sim.llm.echo"]
        }, context.PluginId));
        _registrations.Add(_registry.Register(Executor, context.PluginId));
        return Task.CompletedTask;
    }

    public Task ActivateAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task DeactivateAsync(CancellationToken cancellationToken)
    {
        foreach (var registration in _registrations)
        {
            registration.Dispose();
        }

        _registrations.Clear();
        return Task.CompletedTask;
    }
}

public sealed class SubPluginIntegrationTests
{
    [Fact]
    public async Task Sub_plugin_contributes_skills_capabilities_discipline_framework_and_trainer()
    {
        var registry = new AiExtensionRegistry();
        await using var harness = AiTestHarness.Create(registry: registry);
        var subPlugin = new SimulatedLlmSubPlugin(registry);
        var subPluginBuilder = new PluginBuilder();
        subPlugin.Configure(subPluginBuilder);

        // The sub-plugin uses the standard AIO plugin builder for capabilities, skills and categories.
        var capability = Assert.Single(subPluginBuilder.Capabilities).Descriptor;
        Assert.Equal("sim.llm.echo", capability.Id);
        var skill = Assert.Single(subPluginBuilder.Skills).Descriptor;
        Assert.Equal("sim-llm-guide", skill.Id);
        Assert.Contains("Simulated LLM Guide", skill.Instructions);
        Assert.Equal("ai.llm.test", Assert.Single(subPluginBuilder.Categories).Descriptor.Id);

        // The same plugin registers SDK extensions: discipline, vendor framework and training executor.
        await subPlugin.InitializeAsync(harness.Context, CancellationToken.None);

        var disciplines = await harness.InvokeOkAsync(CapabilityIds.DisciplineList);
        var llm = Assert.Single(disciplines["disciplines"]!.AsArray(), item => item!["id"]!.GetValue<string>() == "llm")!;
        Assert.Equal("specialist", llm["source"]!.GetValue<string>());
        Assert.Contains("sim-llm-guide", llm["skills"]!.AsArray().Select(node => node!.GetValue<string>()));
        Assert.Contains("sim.llm.echo", llm["capabilities"]!.AsArray().Select(node => node!.GetValue<string>()));
        Assert.Contains("sim-pytorch", llm["frameworks"]!.AsArray().Select(node => node!.GetValue<string>()));

        var frameworks = await harness.InvokeOkAsync(CapabilityIds.FrameworkList, new { disciplineId = "llm" });
        var framework = Assert.Single(frameworks["frameworks"]!.AsArray());
        Assert.Equal("sim-pytorch", framework!["id"]!.GetValue<string>());
        Assert.Equal("Simulated PyTorch", framework["name"]!.GetValue<string>());
        Assert.Contains("cuda", framework["acceleratorBackends"]!.AsArray().Select(node => node!.GetValue<string>()));
        Assert.Contains("Ask the user which framework", frameworks["guidance"]![0]!.GetValue<string>());

        var executors = await harness.InvokeOkAsync(CapabilityIds.ExtensionList, new { kind = AiExtensionKinds.TrainingExecutor });
        Assert.Equal("sim.llm.trainer", Assert.Single(executors["extensions"]!.AsArray())!["id"]!.GetValue<string>());

        // The root container now guides the user through project creation, framework selection and background training for this discipline.
        var created = await harness.InvokeOkAsync(CapabilityIds.ProjectCreate, new
        {
            name = "Small LLM project",
            objective = "Build a small language model baseline.",
            disciplineId = "llm",
            frameworkId = "sim-pytorch"
        });
        Assert.Equal("llm", created["project"]!["disciplineId"]!.GetValue<string>());
        Assert.Equal("sim-pytorch", created["project"]!["frameworkId"]!.GetValue<string>());
        Assert.Contains(created["guidance"]!.AsArray(), item => item!.GetValue<string>().Contains("Simulated PyTorch", StringComparison.Ordinal));
        Assert.Contains(created["guidance"]!.AsArray(), item => item!.GetValue<string>().Contains("sim-llm-guide", StringComparison.Ordinal));

        var experiment = await harness.CreateExperimentAsync(name: "LLM baseline experiment");
        var experimentId = experiment["experiment"]!["id"]!.GetValue<string>();
        Assert.Equal("sim-pytorch", experiment["experiment"]!["frameworkId"]!.GetValue<string>());
        Assert.Equal("llm", experiment["experiment"]!["disciplineId"]!.GetValue<string>());

        // The executor is resolved implicitly because it is the only registered executor for discipline 'llm'.
        var submit = await harness.InvokeOkAsync(CapabilityIds.TrainingSubmit, new { experimentId });
        var jobId = submit["jobId"]!.GetValue<string>();
        Assert.Equal("sim.llm.trainer", submit["executorId"]!.GetValue<string>());
        Assert.Equal("sim-pytorch", submit["frameworkId"]!.GetValue<string>());
        await subPlugin.Executor.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal("sim-pytorch", subPlugin.Executor.LastValidation!.Job.FrameworkId);
        Assert.Equal("llm", subPlugin.Executor.LastValidation.Experiment.DisciplineId);
        subPlugin.Executor.Gate.TrySetResult();

        await AiTestHarness.WaitUntilAsync(async () =>
        {
            var status = await harness.InvokeOkAsync(CapabilityIds.TrainingStatus, new { jobId });
            return status["terminal"]!.GetValue<bool>();
        }, "sub-plugin training job to complete");
        var finalStatus = await harness.InvokeOkAsync(CapabilityIds.TrainingStatus, new { jobId });
        Assert.Equal(AiJobStates.Succeeded, finalStatus["status"]!.GetValue<string>());
        Assert.Equal(AiExperimentStatuses.Completed, (await harness.InvokeOkAsync(CapabilityIds.ExperimentGet, new { experimentId }))["experiment"]!["status"]!.GetValue<string>());

        // Deactivating the sub-plugin removes its registrations cleanly without touching the root container.
        await subPlugin.DeactivateAsync(CancellationToken.None);
        var afterDeactivation = await harness.InvokeOkAsync(CapabilityIds.DisciplineList);
        Assert.DoesNotContain(afterDeactivation["disciplines"]!.AsArray(), item => item!["id"]!.GetValue<string>() == "llm");
        var frameworksAfter = await harness.InvokeOkAsync(CapabilityIds.FrameworkList);
        Assert.Equal(0, frameworksAfter["count"]!.GetValue<int>());
        await harness.InvokeFailAsync(CapabilityIds.TrainingSubmit, new { experimentId }, AiErrorCodes.ExecutorNotFound);
    }
}
