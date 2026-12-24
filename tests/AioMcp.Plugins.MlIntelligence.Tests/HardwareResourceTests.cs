using AioMcp.Plugins.MlIntelligence.Runtime;

namespace AioMcp.Plugins.MlIntelligence.Tests;

public sealed class HardwareResourceTests
{
    private const long GiB = 1024L * 1024 * 1024;

    private static StubResourceProvider GpuProvider() => new()
    {
        Id = "test.gpu-provider",
        Snapshot = new AiResourceSnapshot
        {
            ProviderId = "test.gpu-provider",
            MachineName = "gpu-node-1",
            Cpu = new AiCpuInfo { Architecture = "arm64", LogicalCores = 16 },
            Memory = new AiMemoryInfo { TotalBytes = 64 * GiB, AvailableBytes = 48 * GiB },
            Storage = new AiStorageInfo { Path = "/data", TotalBytes = 500 * GiB, AvailableBytes = 200 * GiB },
            Gpus =
            [
                new AiGpuInfo
                {
                    Index = 0,
                    Vendor = "NVIDIA",
                    Model = "Test GPU",
                    DriverVersion = "555.0",
                    MemoryTotalBytes = 8 * GiB,
                    AccelerationBackend = "cuda"
                }
            ],
            AccelerationBackends = ["cpu", "cuda"],
            Capabilities = [AiResourceCapabilities.Cpu, AiResourceCapabilities.Memory, AiResourceCapabilities.Storage, AiResourceCapabilities.GpuInventory]
        }
    };

    [Fact]
    public async Task Hardware_discovery_merges_providers_and_isolates_failures()
    {
        await using var harness = AiTestHarness.Create();
        await harness.CreateProjectAsync();

        using var gpuRegistration = harness.Registry.Register(GpuProvider(), "test.gpu.plugin");
        using var brokenRegistration = harness.Registry.Register(new StubResourceProvider
        {
            Id = "test.broken-provider",
            Exception = new InvalidOperationException("probe crashed")
        }, "test.broken.plugin");
        using var duplicateLocalRegistration = harness.Registry.Register(new StubResourceProvider
        {
            Id = LocalHardwareResourceProvider.ProviderIdentifier,
            Snapshot = new AiResourceSnapshot { ProviderId = LocalHardwareResourceProvider.ProviderIdentifier }
        }, "test.duplicate.plugin");

        var discovered = await harness.InvokeOkAsync(CapabilityIds.HardwareDiscover);
        var providers = discovered["providers"]!.AsArray();
        Assert.Equal(2, providers.Count);

        var local = Assert.Single(providers, entry => entry!["providerId"]!.GetValue<string>() == LocalHardwareResourceProvider.ProviderIdentifier)!;
        var localSnapshot = local["snapshot"]!;
        Assert.Equal(Environment.ProcessorCount, localSnapshot["cpu"]!["logicalCores"]!.GetValue<int>());
        Assert.True(localSnapshot["memory"]!["totalBytes"]!.GetValue<long>() > 0);
        Assert.NotNull(localSnapshot["storage"]!["availableBytes"]);
        Assert.Equal("cpu", Assert.Single(localSnapshot["accelerationBackends"]!.AsArray())!.GetValue<string>());
        Assert.Empty(localSnapshot["gpus"]!.AsArray());
        Assert.DoesNotContain(AiResourceCapabilities.GpuInventory, localSnapshot["capabilities"]!.AsArray().Select(node => node!.GetValue<string>()));
        Assert.Contains(localSnapshot["warnings"]!.AsArray(), warning => warning!.GetValue<string>().Contains("GPU inventory", StringComparison.Ordinal));

        var gpu = Assert.Single(providers, entry => entry!["providerId"]!.GetValue<string>() == "test.gpu-provider")!;
        Assert.Equal("Test GPU", gpu["snapshot"]!["gpus"]![0]!["model"]!.GetValue<string>());
        Assert.Equal(8 * GiB, gpu["snapshot"]!["gpus"]![0]!["memoryTotalBytes"]!.GetValue<long>());
        Assert.Contains(AiResourceCapabilities.GpuInventory, gpu["snapshot"]!["capabilities"]!.AsArray().Select(node => node!.GetValue<string>()));

        var errors = discovered["errors"]!.AsArray();
        var broken = Assert.Single(errors);
        Assert.Equal("test.broken-provider", broken!["providerId"]!.GetValue<string>());
        Assert.Equal("provider_failed", broken["errorCode"]!.GetValue<string>());
        Assert.Contains("probe crashed", broken["error"]!.GetValue<string>());
        Assert.Contains(discovered["warnings"]!.AsArray(), warning => warning!.GetValue<string>().Contains("built-in provider identifier", StringComparison.Ordinal));
        Assert.NotEmpty(discovered["guidance"]!.AsArray());

        var withProject = await harness.InvokeOkAsync(CapabilityIds.HardwareDiscover, new { projectPath = ".", refresh = true });
        Assert.NotNull(withProject["projectId"]);
        await harness.InvokeFailAsync(CapabilityIds.HardwareDiscover, new { projectPath = "missing" }, AiErrorCodes.ProjectNotFound);
    }

    [Fact]
    public async Task Deployment_guidance_assesses_local_fit_and_unknown_gpu_honestly()
    {
        await using var harness = AiTestHarness.Create();
        await harness.CreateProjectAsync();

        // No requirements, no providers: no fit claim is fabricated.
        var bare = await harness.InvokeOkAsync(CapabilityIds.DeploymentGuidance);
        Assert.Null(bare["localSufficient"]);
        Assert.Empty(bare["checks"]!.AsArray());
        Assert.Contains(bare["notes"]!.AsArray(), note => note!.GetValue<string>().Contains("No resource requirements were supplied", StringComparison.Ordinal));
        Assert.Contains(bare["notes"]!.AsArray(), note => note!.GetValue<string>().Contains("No deployment providers are currently registered", StringComparison.Ordinal));
        Assert.Empty(bare["deploymentProviders"]!.AsArray());
        Assert.Single(bare["hardware"]!["providers"]!.AsArray());

        // Without an accelerator provider, GPU facts are reported as unknown, never as satisfied or zero.
        var unknownGpu = await harness.InvokeOkAsync(CapabilityIds.DeploymentGuidance, new
        {
            requirements = new
            {
                cpuCores = 1,
                memoryBytes = 64L * 1024 * 1024,
                diskBytes = 1024L,
                gpuCount = 1,
                gpuMemoryBytes = 8 * GiB,
                acceleratorBackends = new[] { "cuda" }
            }
        });
        Assert.Null(unknownGpu["localSufficient"]);
        var checks = unknownGpu["checks"]!.AsArray();
        Assert.Equal("satisfied", SingleCheck(checks, "cpuCores")["status"]!.GetValue<string>());
        Assert.Equal("satisfied", SingleCheck(checks, "memoryBytes")["status"]!.GetValue<string>());
        Assert.Equal("satisfied", SingleCheck(checks, "diskBytes")["status"]!.GetValue<string>());
        Assert.Equal("unknown", SingleCheck(checks, "gpuCount")["status"]!.GetValue<string>());
        Assert.Equal("unknown", SingleCheck(checks, "gpuMemoryBytes")["status"]!.GetValue<string>());
        Assert.Equal("unknown", SingleCheck(checks, "acceleratorBackend:cuda")["status"]!.GetValue<string>());
        Assert.Equal(3, unknownGpu["unknowns"]!.AsArray().Count);
        Assert.Empty(unknownGpu["limitingFactors"]!.AsArray());
        Assert.Contains(unknownGpu["recommendations"]!.AsArray(), item => item!.GetValue<string>().Contains("resource provider", StringComparison.OrdinalIgnoreCase));
        await harness.InvokeFailAsync(CapabilityIds.DeploymentGuidance, new { requirements = new { cpuCores = -1 } }, AiErrorCodes.InvalidArguments);

        // With an accelerator provider and a deployment integration, guidance reflects the real discovered capabilities.
        using var gpuRegistration = harness.Registry.Register(GpuProvider(), "test.gpu.plugin");
        using var deploymentRegistration = harness.Registry.Register(new StubDeploymentProvider(), "test.deploy.plugin");
        var fit = await harness.InvokeOkAsync(CapabilityIds.DeploymentGuidance, new
        {
            requirements = new
            {
                cpuCores = 1,
                gpuCount = 1,
                gpuMemoryBytes = 8 * GiB,
                acceleratorBackends = new[] { "cuda" }
            }
        });
        Assert.True(fit["localSufficient"]!.GetValue<bool>());
        Assert.All(fit["checks"]!.AsArray(), check => Assert.Equal("satisfied", check!["status"]!.GetValue<string>()));
        Assert.Empty(fit["limitingFactors"]!.AsArray());
        Assert.Empty(fit["unknowns"]!.AsArray());
        Assert.Contains(fit["recommendations"]!.AsArray(), item => item!.GetValue<string>().Contains("satisfies every stated requirement", StringComparison.Ordinal));
        Assert.Contains(fit["notes"]!.AsArray(), note => note!.GetValue<string>().Contains("test.cloud-deployer", StringComparison.Ordinal));
        var deployProvider = Assert.Single(fit["deploymentProviders"]!.AsArray());
        Assert.Equal("test.cloud-deployer", deployProvider!["id"]!.GetValue<string>());
        Assert.Contains("aws-sagemaker", deployProvider["targets"]!.AsArray().Select(node => node!.GetValue<string>()));
        Assert.Equal(2, fit["hardware"]!["providers"]!.AsArray().Count);

        var targeted = await harness.InvokeOkAsync(CapabilityIds.DeploymentGuidance, new
        {
            targetKind = "aws-sagemaker",
            requirements = new { cpuCores = 1, gpuCount = 1, gpuMemoryBytes = 8 * GiB }
        });
        Assert.True(targeted["localSufficient"]!.GetValue<bool>());
        Assert.Single(targeted["deploymentProviders"]!.AsArray());

        var unsupportedTarget = await harness.InvokeOkAsync(CapabilityIds.DeploymentGuidance, new
        {
            targetKind = "kubernetes",
            requirements = new { cpuCores = 1, gpuCount = 1 }
        });
        Assert.Empty(unsupportedTarget["deploymentProviders"]!.AsArray());
        Assert.Contains(unsupportedTarget["notes"]!.AsArray(), note => note!.GetValue<string>().Contains("No registered deployment provider supports target kind 'kubernetes'", StringComparison.Ordinal));

        // Requirements beyond local capacity are unmet and produce concrete limiting factors and recommendations.
        var tooLarge = await harness.InvokeOkAsync(CapabilityIds.DeploymentGuidance, new
        {
            requirements = new
            {
                gpuCount = 4,
                gpuMemoryBytes = 16 * GiB,
                acceleratorBackends = new[] { "cuda", "rocm" }
            }
        });
        Assert.False(tooLarge["localSufficient"]!.GetValue<bool>());
        Assert.Equal("unsatisfied", SingleCheck(tooLarge["checks"]!.AsArray(), "gpuCount")["status"]!.GetValue<string>());
        Assert.Equal(1, SingleCheck(tooLarge["checks"]!.AsArray(), "gpuCount")["available"]!.GetValue<int>());
        Assert.Equal("unsatisfied", SingleCheck(tooLarge["checks"]!.AsArray(), "gpuMemoryBytes")["status"]!.GetValue<string>());
        Assert.Equal("unsatisfied", SingleCheck(tooLarge["checks"]!.AsArray(), "acceleratorBackend:rocm")["status"]!.GetValue<string>());
        Assert.Equal(3, tooLarge["limitingFactors"]!.AsArray().Count);
        Assert.Contains(tooLarge["recommendations"]!.AsArray(), item => item!.GetValue<string>().Contains("remote GPU", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(tooLarge["recommendations"]!.AsArray(), item => item!.GetValue<string>().Contains("does not satisfy every stated requirement", StringComparison.Ordinal));
        Assert.Contains(tooLarge["notes"]!.AsArray(), note => note!.GetValue<string>().Contains("registered deployment providers", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task External_resource_search_pages_with_cursors_and_provider_continuation()
    {
        await using var harness = AiTestHarness.Create();
        var hub = new PagedExternalApiProvider(count: 45, mode: "cursor");
        using var hubRegistration = harness.Registry.Register(hub, "test.hub.plugin");

        // A single registered provider can be resolved implicitly.
        var first = await harness.InvokeOkAsync(CapabilityIds.ResourceSearch, new { resourceType = "dataset", pageSize = 10, sortBy = "id", sortDirection = "asc" });
        Assert.Equal("test-hub", first["provider"]!.GetValue<string>());
        Assert.Equal(10, first["count"]!.GetValue<int>());
        var pagination = first["pagination"]!;
        Assert.Equal(30, pagination["totalCount"]!.GetValue<int>());
        Assert.True(pagination["hasMore"]!.GetValue<bool>());
        Assert.Equal("offset:10", pagination["nextCursor"]!.GetValue<string>());
        Assert.Equal(10, pagination["pageSize"]!.GetValue<int>());
        Assert.Equal("", first["metadata"]!["appliedQuery"]!.GetValue<string>());
        Assert.Contains("More results are available", Assert.Single(first["guidance"]!.AsArray())!.GetValue<string>());
        Assert.All(first["results"]!.AsArray(), item => Assert.Equal("dataset", item!["resource"]!["resourceType"]!.GetValue<string>()));

        // Follow cursors across every page: no artificial truncation to a single response.
        var collected = new List<string>();
        collected.AddRange(first["results"]!.AsArray().Select(item => item!["resource"]!["externalId"]!.GetValue<string>()));
        var cursor = pagination["nextCursor"]!.GetValue<string>();
        var pages = 1;
        while (cursor is not null)
        {
            var page = await harness.InvokeOkAsync(CapabilityIds.ResourceSearch, new { resourceType = "dataset", pageSize = 10, sortBy = "id", sortDirection = "asc", cursor });
            pages++;
            collected.AddRange(page["results"]!.AsArray().Select(item => item!["resource"]!["externalId"]!.GetValue<string>()));
            pagination = page["pagination"]!;
            cursor = pagination["hasMore"]!.GetValue<bool>() ? pagination["nextCursor"]?.GetValue<string>() : null;
        }

        Assert.Equal(3, pages);
        Assert.Equal(30, collected.Count);
        Assert.Equal(30, collected.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(3, hub.SearchCalls);
        Assert.Equal("dataset", hub.LastRequest!.ResourceType);

        // Query, filter, sort direction and page size flow through the normalized request.
        var queried = await harness.InvokeOkAsync(CapabilityIds.ResourceSearch, new { query = "item-0", pageSize = 4 });
        Assert.Equal(10, queried["pagination"]!["totalCount"]!.GetValue<int>());
        Assert.Equal(4, queried["count"]!.GetValue<int>());
        Assert.All(queried["results"]!.AsArray(), item => Assert.Contains("item-0", item!["resource"]!["externalId"]!.GetValue<string>()));
        var filtered = await harness.InvokeOkAsync(CapabilityIds.ResourceSearch, new { filters = new Dictionary<string, string> { ["license"] = "mit" }, pageSize = 50 });
        Assert.Equal(23, filtered["pagination"]!["totalCount"]!.GetValue<int>());
        Assert.Equal(23, filtered["count"]!.GetValue<int>());
        Assert.False(filtered["pagination"]!["hasMore"]!.GetValue<bool>());
        Assert.Null(filtered["pagination"]!["nextCursor"]);
        var descending = await harness.InvokeOkAsync(CapabilityIds.ResourceSearch, new { resourceType = "dataset", sortDirection = "desc", pageSize = 3 });
        Assert.Equal("item-44", descending["results"]![0]!["resource"]!["externalId"]!.GetValue<string>());

        // Input validation produces actionable errors.
        await harness.InvokeFailAsync(CapabilityIds.ResourceSearch, new { pageSize = 0 }, AiErrorCodes.InvalidArguments);
        await harness.InvokeFailAsync(CapabilityIds.ResourceSearch, new { pageSize = 201 }, AiErrorCodes.InvalidArguments);
        await harness.InvokeFailAsync(CapabilityIds.ResourceSearch, new { sortDirection = "sideways" }, AiErrorCodes.InvalidArguments);
        var badType = await harness.InvokeFailAsync(CapabilityIds.ResourceSearch, new { resourceType = "paper" }, AiErrorCodes.InvalidArguments);
        Assert.Contains("Supported types", badType.Error);

        // Provider errors keep their stable code and identify the provider.
        hub.SearchException = new AiProviderException("Too many requests; retry later.", "rate_limited", retryable: true);
        var failure = await harness.InvokeFailAsync(CapabilityIds.ResourceSearch, new { query = "x" }, "rate_limited");
        Assert.Contains("test-hub", failure.Error);
        Assert.Contains("Too many requests", failure.Error);
        hub.SearchException = null;
        Assert.Contains(harness.Events<AiCapabilityExecutedEvent>(), evt => evt.CapabilityId == CapabilityIds.ResourceSearch && !evt.Succeeded && evt.ErrorCode == "rate_limited");

        // Resource inspection returns detailed metadata or a structured not-found error.
        var inspected = await harness.InvokeOkAsync(CapabilityIds.ResourceInspect, new { externalId = "item-01" });
        Assert.Equal("test-hub", inspected["provider"]!.GetValue<string>());
        Assert.Equal("item-01", inspected["resource"]!["externalId"]!.GetValue<string>());
        Assert.Equal(1234, inspected["details"]!["metadata"]!["downloads"]!.GetValue<int>());
        Assert.Contains("synthetic", inspected["details"]!["tags"]!.AsArray().Select(node => node!.GetValue<string>()));
        var notFound = await harness.InvokeFailAsync(CapabilityIds.ResourceInspect, new { externalId = "missing-item" }, AiErrorCodes.ResourceNotFound);
        Assert.Contains("ai.resource.search", notFound.Error);

        hub.InspectException = new AiProviderException("Rate limit exceeded.", "rate_limited", retryable: true);
        var inspectFailure = await harness.InvokeFailAsync(CapabilityIds.ResourceInspect, new { externalId = "item-01" }, "rate_limited");
        Assert.Contains("test-hub", inspectFailure.Error);
        hub.InspectException = null;

        // A second provider makes implicit resolution ambiguous until the caller chooses.
        using var secondRegistration = harness.Registry.Register(new PagedExternalApiProvider(count: 7) { Id = "test-hub-two" }, "test.hub.plugin");
        var ambiguousSearch = await harness.InvokeFailAsync(CapabilityIds.ResourceSearch, new { }, AiErrorCodes.ProviderAmbiguous);
        Assert.Contains("test-hub", ambiguousSearch.Error);
        Assert.Contains("test-hub-two", ambiguousSearch.Error);
        await harness.InvokeFailAsync(CapabilityIds.ResourceInspect, new { externalId = "item-01" }, AiErrorCodes.ProviderAmbiguous);
        var unknownProvider = await harness.InvokeFailAsync(CapabilityIds.ResourceSearch, new { provider = "nope" }, AiErrorCodes.ProviderNotFound);
        Assert.Contains("test-hub", unknownProvider.Error);
        var chosen = await harness.InvokeOkAsync(CapabilityIds.ResourceInspect, new { provider = "test-hub-two", externalId = "item-03" });
        Assert.Equal("test-hub-two", chosen["provider"]!.GetValue<string>());
    }

    [Fact]
    public async Task External_search_supports_provider_specific_continuation_and_honest_pagination_gaps()
    {
        await using var harness = AiTestHarness.Create();

        // Providers that paginate via an opaque provider continuation instead of a cursor.
        var continuationHub = new PagedExternalApiProvider(count: 13, mode: "continuation") { Id = "test-hub-continuation" };
        using var continuationRegistration = harness.Registry.Register(continuationHub, "test.hub.plugin");
        var collected = new List<string>();
        var continuation = new Dictionary<string, string>();
        var pages = 0;
        while (true)
        {
            var page = await harness.InvokeOkAsync(CapabilityIds.ResourceSearch, new { provider = "test-hub-continuation", pageSize = 5, continuation });
            pages++;
            collected.AddRange(page["results"]!.AsArray().Select(item => item!["resource"]!["externalId"]!.GetValue<string>()));
            var pagination = page["pagination"]!;
            Assert.Null(pagination["nextCursor"]);
            if (!pagination["hasMore"]!.GetValue<bool>())
            {
                Assert.Empty(pagination["providerContinuation"]!.AsObject());
                break;
            }

            var token = pagination["providerContinuation"]!["pageToken"]!.GetValue<string>();
            Assert.StartsWith("tok:", token);
            Assert.Contains("continuation=pagination.providerContinuation", Assert.Single(page["guidance"]!.AsArray())!.GetValue<string>());
            continuation = new Dictionary<string, string> { ["pageToken"] = token };
        }

        Assert.Equal(3, pages);
        Assert.Equal(13, collected.Count);
        Assert.Equal(13, collected.Distinct(StringComparer.Ordinal).Count());

        // A provider that sets a cursor without hasMore is normalized so callers cannot miss later pages.
        using var cursorOnlyRegistration = harness.Registry.Register(new PagedExternalApiProvider(count: 8, mode: "cursor-without-hasmore") { Id = "test-hub-cursor-only" }, "test.hub.plugin");
        var cursorOnlyCollected = new List<string>();
        string? cursor = null;
        var cursorPages = 0;
        while (true)
        {
            var page = await harness.InvokeOkAsync(CapabilityIds.ResourceSearch, new { provider = "test-hub-cursor-only", pageSize = 3, cursor });
            cursorPages++;
            cursorOnlyCollected.AddRange(page["results"]!.AsArray().Select(item => item!["resource"]!["externalId"]!.GetValue<string>()));
            var pagination = page["pagination"]!;
            if (!pagination["hasMore"]!.GetValue<bool>())
            {
                break;
            }

            cursor = pagination["nextCursor"]!.GetValue<string>();
        }

        Assert.Equal(3, cursorPages);
        Assert.Equal(8, cursorOnlyCollected.Distinct(StringComparer.Ordinal).Count());

        // A provider that claims more results without any way to continue is surfaced as a warning, not hidden.
        using var brokenPagingRegistration = harness.Registry.Register(new PagedExternalApiProvider(count: 12, mode: "hasmore-no-tokens") { Id = "test-hub-broken-paging" }, "test.hub.plugin");
        var brokenPaging = await harness.InvokeOkAsync(CapabilityIds.ResourceSearch, new { provider = "test-hub-broken-paging", pageSize = 5 });
        Assert.True(brokenPaging["pagination"]!["hasMore"]!.GetValue<bool>());
        Assert.Null(brokenPaging["pagination"]!["nextCursor"]);
        Assert.Empty(brokenPaging["pagination"]!["providerContinuation"]!.AsObject());
        Assert.Contains(brokenPaging["warnings"]!.AsArray(), warning => warning!.GetValue<string>().Contains("neither nextCursor nor providerContinuation", StringComparison.Ordinal));
        Assert.Contains(brokenPaging["guidance"]!.AsArray(), item => item!.GetValue<string>().Contains("More results are available", StringComparison.Ordinal));
    }

    private static JsonNode SingleCheck(JsonArray checks, string requirement) =>
        Assert.Single(checks, check => check!["requirement"]!.GetValue<string>() == requirement)!;
}
