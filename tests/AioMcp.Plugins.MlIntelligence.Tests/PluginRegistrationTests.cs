using System.Text.Json.Nodes;
using AioMcp.MlIntelligence.Sdk;
using AioMcp.MlIntelligence.Sdk.Eventing;
using AioMcp.Plugins.MlIntelligence;
using AioMcp.Plugins.MlIntelligence.Runtime;
using AioMcp.Plugins.MlIntelligence.Skills;

namespace AioMcp.Plugins.MlIntelligence.Tests;

public sealed class PluginRegistrationTests
{
    [Fact]
    public void Plugin_registers_categories_capabilities_and_skills_without_duplicates()
    {
        var builder = new PluginBuilder();
        new MlIntelligencePlugin().Configure(builder);

        var capabilityIds = builder.Capabilities.Select(item => item.Descriptor.Id).ToList();
        Assert.Equal(27, capabilityIds.Count);
        Assert.Equal(27, capabilityIds.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(CapabilityIds.All.OrderBy(id => id), capabilityIds.OrderBy(id => id));

        foreach (var registration in builder.Capabilities)
        {
            var descriptor = registration.Descriptor;
            Assert.StartsWith("ai.", descriptor.Id);
            Assert.False(string.IsNullOrWhiteSpace(descriptor.Name), descriptor.Id);
            Assert.False(string.IsNullOrWhiteSpace(descriptor.Description), descriptor.Id);
            Assert.NotNull(descriptor.InputSchema);
            Assert.Equal(JsonValueKind.Object, descriptor.InputSchema!.GetValueKind());
            Assert.NotEmpty(descriptor.Tags);
            Assert.NotEmpty(descriptor.Categories);
        }

        var categories = builder.Categories.Select(item => item.Descriptor).ToList();
        Assert.Contains(categories, category => category.Id == "ai.development" && category.Parent is null);
        Assert.Contains(categories, category => category.Id == "ai.development.fundamentals" && category.Parent == "ai.development");
        Assert.All(categories, category =>
        {
            Assert.NotEmpty(category.Capabilities);
            Assert.NotEmpty(category.Skills);
            Assert.Equal(category.Capabilities.Count, category.Capabilities.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        });

        var skills = builder.Skills.Select(item => item.Descriptor).ToList();
        Assert.Equal(10, skills.Count);
        Assert.Equal(AiSkillCatalog.SkillIds.OrderBy(id => id), skills.Select(skill => skill.Id).OrderBy(id => id));
        Assert.Equal(10, skills.Select(skill => skill.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(skills, skill =>
        {
            Assert.False(string.IsNullOrWhiteSpace(skill.Name));
            Assert.False(string.IsNullOrWhiteSpace(skill.Description));
            Assert.True(skill.Instructions.Length > 400, $"Skill '{skill.Id}' instructions look too short.");
            Assert.Contains("#", skill.Instructions[..Math.Min(80, skill.Instructions.Length)]);
            Assert.NotEmpty(skill.Examples);
            Assert.NotEmpty(skill.WorkflowGuidance);
            Assert.NotEmpty(skill.Categories);
            Assert.All(skill.Dependencies, dependency => Assert.Contains(dependency, AiSkillCatalog.SkillIds));
            Assert.All(skill.RecommendedCapabilities, capability => Assert.Contains(capability, CapabilityIds.All));
        });
    }

    [Fact]
    public void Manifest_matches_registered_contributions_and_entry_point()
    {
        var root = FindRepositoryRoot();
        var manifest = JsonNode.Parse(File.ReadAllText(Path.Combine(root, "aio.plugin.json")))!.AsObject();

        Assert.Equal("aio.ml-intelligence", manifest["id"]!.GetValue<string>());
        Assert.Equal("1.0.0", manifest["version"]!.GetValue<string>());
        Assert.Equal("1.0.0", manifest["sdkVersion"]!.GetValue<string>());
        Assert.Equal(typeof(MlIntelligencePlugin).Assembly.GetName().Name + ".dll", manifest["entryAssembly"]!.GetValue<string>());
        Assert.Equal(typeof(MlIntelligencePlugin).FullName, manifest["entryType"]!.GetValue<string>());

        var permissions = manifest["permissions"]!.AsArray().Select(node => node!.GetValue<string>()).ToList();
        Assert.Contains("FileSystemRead", permissions);
        Assert.Contains("FileSystemWrite", permissions);
        Assert.DoesNotContain("NetworkAccess", permissions);
        Assert.DoesNotContain("ProcessExecution", permissions);

        var builder = new PluginBuilder();
        new MlIntelligencePlugin().Configure(builder);
        var capabilities = manifest["contributions"]!["capabilities"]!.AsArray().Select(node => node!.GetValue<string>()).OrderBy(id => id).ToList();
        var categories = manifest["contributions"]!["categories"]!.AsArray().Select(node => node!.GetValue<string>()).OrderBy(id => id).ToList();
        var skills = manifest["contributions"]!["skills"]!.AsArray().Select(node => node!.GetValue<string>()).OrderBy(id => id).ToList();

        Assert.Equal(builder.Capabilities.Select(item => item.Descriptor.Id).OrderBy(id => id), capabilities);
        Assert.Equal(builder.Categories.Select(item => item.Descriptor.Id).OrderBy(id => id), categories);
        Assert.Equal(builder.Skills.Select(item => item.Descriptor.Id).OrderBy(id => id), skills);
        Assert.EndsWith(".Sdk", typeof(AiContainerSdkInfo).Assembly.GetName().Name!, StringComparison.Ordinal);
        Assert.Equal("1.0.0", AiContainerSdkInfo.Version);
    }

    [Fact]
    public void Event_type_constants_are_unique_prefixed_and_implemented_by_event_records()
    {
        var constants = typeof(AiEventTypes).GetNestedTypes().SelectMany(type =>
            type.GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
                .Where(field => field.IsLiteral && field.FieldType == typeof(string))
                .Select(field => (field.Name, Value: (string)field.GetRawConstantValue()!))).ToList();

        Assert.True(constants.Count >= 25);
        Assert.All(constants, item => Assert.StartsWith("ai.", item.Value));
        Assert.Equal(constants.Count, constants.Select(item => item.Value).Distinct(StringComparer.Ordinal).Count());

        var eventRecords = typeof(AiEvent).Assembly.GetTypes().Where(type => type.IsSubclassOf(typeof(AiEvent)) && !type.IsAbstract).ToList();
        Assert.Equal(constants.Count, eventRecords.Count);
        Assert.All(eventRecords, type =>
        {
            var instance = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(type);
            var eventType = (string)type.GetProperty(nameof(IAioEvent.EventType))!.GetValue(instance)!;
            Assert.Contains(constants, item => item.Value == eventType);
        });
    }

    [Fact]
    public async Task Plugin_initialises_attaches_runtime_and_deactivates_cleanly()
    {
        await using var harness = AiTestHarness.Create(initialise: false);

        var before = await harness.InvokeAsync(CapabilityIds.ProjectList);
        Assert.False(before.Success);
        Assert.Equal("runtime_not_initialised", before.ErrorCode);

        await harness.InitializeAsync();
        var after = await harness.InvokeAsync(CapabilityIds.ProjectList);
        Assert.True(after.Success, after.Error);

        await harness.DeactivateAsync();
        var deactivated = await harness.InvokeAsync(CapabilityIds.ProjectList);
        Assert.False(deactivated.Success);
        Assert.Equal("runtime_not_initialised", deactivated.ErrorCode);
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "MlIntelligence.slnx")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("Could not locate the repository root from the test output directory.");
    }
}
