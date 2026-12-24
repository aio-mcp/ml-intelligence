using AioMcp.MlIntelligence.Sdk.Abstractions;

namespace AioMcp.Plugins.MlIntelligence.Tests;

public sealed class ExtensionRegistryTests
{
    [Fact]
    public void Registry_stores_extensions_by_contract_and_supports_disposal_and_owner_cleanup()
    {
        var registry = new AiExtensionRegistry();
        var discipline = new TestDiscipline();
        var template = new TestProjectTemplate();
        var provider = new TestProjectProvider();
        var framework = new TestFramework();

        var disciplineToken = registry.Register(discipline, "owner.one");
        var templateToken = registry.Register(template);
        var providerToken = registry.Register(provider, "owner.two");
        var frameworkToken = registry.Register(framework, "owner.one");

        Assert.Same(discipline, registry.Find<IAiDiscipline>("TEST-VISION"));
        Assert.Same(template, registry.Find<IAiProjectTemplate>("test-vision-template"));
        Assert.Same(framework, registry.Find<IAiFramework>("pytorch"));
        Assert.Single(registry.GetAll<IAiDiscipline>());
        Assert.Single(registry.GetAll<IAiFramework>());
        Assert.DoesNotContain(registry.GetAll<IAiProjectTemplate>(), item => item.Id != "test-vision-template");
        Assert.Null(registry.Find<IAiProjectTemplate>("missing"));
        Assert.Null(registry.Find<IAiDiscipline>("missing"));

        var snapshot = registry.Snapshot();
        Assert.Equal(4, snapshot.Count);
        Assert.Contains(snapshot, item => item.Kind == AiExtensionKinds.Discipline && item.OwnerPluginId == "owner.one" && item.Extension.Id == "test-vision");
        Assert.Contains(snapshot, item => item.Kind == AiExtensionKinds.ProjectTemplate && item.OwnerPluginId is null);
        Assert.Contains(snapshot, item => item.Kind == AiExtensionKinds.Framework && item.OwnerPluginId == "owner.one" && item.Extension.Id == "pytorch");
        Assert.Contains(snapshot, item => item.Kind == AiExtensionKinds.ProjectProvider && item.OwnerPluginId == "owner.two");

        // Duplicate ids within a contract are rejected with an actionable message; different contracts may share ids.
        var duplicate = Assert.Throws<InvalidOperationException>(() => registry.Register(new TestDiscipline(), "owner.three"));
        Assert.Contains("test-vision", duplicate.Message);
        Assert.Contains("owner.one", duplicate.Message);
        Assert.Contains("discipline", duplicate.Message);
        using var sameIdDifferentContract = registry.Register(new TestFramework { Id = "test-vision" }, "owner.three");
        Assert.Equal(2, registry.GetAll<IAiFramework>().Count);

        // Disposal is idempotent and removal is precise.
        disciplineToken.Dispose();
        disciplineToken.Dispose();
        Assert.Null(registry.Find<IAiDiscipline>("test-vision"));
        Assert.NotNull(registry.Find<IAiProjectTemplate>("test-vision-template"));

        // Owner cleanup removes only that owner's registrations.
        Assert.Equal(1, registry.UnregisterAll("owner.one"));
        Assert.Null(registry.Find<IAiFramework>("pytorch"));
        Assert.NotNull(registry.Find<IAiProjectProvider>("test.vision.projects"));
        Assert.Equal(0, registry.UnregisterAll("unknown.owner"));
        Assert.Equal(0, registry.UnregisterAll(""));

        // Unregister by id works per contract.
        Assert.True(registry.Unregister<IAiProjectTemplate>("test-vision-template"));
        Assert.False(registry.Unregister<IAiProjectTemplate>("test-vision-template"));
        templateToken.Dispose();
        providerToken.Dispose();
        frameworkToken.Dispose();
        sameIdDifferentContract.Dispose();
        Assert.Empty(registry.Snapshot());
        Assert.Empty(registry.GetAll<IAiFramework>());
    }

    [Fact]
    public void Registry_rejects_empty_identifiers_and_null_extensions()
    {
        var registry = new AiExtensionRegistry();
        Assert.Throws<ArgumentNullException>(() => registry.Register((IAiDiscipline)null!));
        var invalid = Assert.Throws<InvalidOperationException>(() => registry.Register(new TestDiscipline { Id = " " }));
        Assert.Contains("non-empty Id", invalid.Message);

        // Editable manifest sanity: the shared registry is exposed for sub-plugins.
        Assert.NotNull(AiContainerExtensions.Shared);
        Assert.NotNull(AiContainerSdkInfo.RootPluginId);
    }
}
