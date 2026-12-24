using AIO.Sdk.Capabilities;
using AioMcp.MlIntelligence.Sdk.Abstractions;
using AioMcp.MlIntelligence.Sdk.Models;
using AioMcp.Plugins.MlIntelligence.Runtime;

namespace AioMcp.Plugins.MlIntelligence.Capabilities;

internal sealed class HardwareDiscoverCapability : AiCapabilityBase
{
    public override CapabilityDescriptor Describe() => new()
    {
        Id = CapabilityIds.HardwareDiscover,
        Name = "Discover Hardware and Resources",
        Description =
            "Discovers compute resources by aggregating the built-in local provider (CPU, memory, storage) with every registered resource provider (for example GPU or cluster providers from specialist sub-plugins). " +
            "Reports unknown GPU data honestly instead of guessing and isolates provider failures. Use before recommending model sizes, batch sizes or training scale.",
        Tags = ["ai", "hardware", "gpu", "cpu", "memory", "storage", "resources", "discover"],
        Categories = ["ai.development", "ai.development.fundamentals"],
        Inputs = ["project-path"],
        Outputs = ["hardware-report"],
        Skills = ["ai-hardware-and-resources", "ai-guided-development"],
        InputSchema = Schema("""
        {
          "type": "object",
          "properties": {
            "projectPath": { "type": "string", "description": "Optional AI project path whose volume should be inspected for free storage." },
            "refresh": { "type": "boolean", "default": false, "description": "Ask providers to refresh cached data." }
          }
        }
        """),
        Permissions = []
    };

    protected override async Task<CapabilityResult> ExecuteCoreAsync(MlIntelligenceRuntime runtime, CapabilityInvocation invocation, CancellationToken cancellationToken)
    {
        string? projectId = null;
        string rootPath = runtime.Context.Project.RootPath;
        var projectPathArg = OptionalString(invocation, "projectPath");
        if (projectPathArg is not null)
        {
            var paths = runtime.Projects.ResolvePaths(projectPathArg);
            var project = await runtime.Projects.LoadAsync(paths, cancellationToken).ConfigureAwait(false);
            projectId = project.Id;
            rootPath = paths.RootPath;
        }

        var discovery = await runtime.Hardware.DiscoverAsync(rootPath, OptionalBool(invocation, "refresh") ?? false, cancellationToken).ConfigureAwait(false);
        return CapabilityResult.Ok(new
        {
            capturedAt = discovery.CapturedAt,
            projectId,
            projectPath = projectPathArg,
            providers = discovery.Providers.Select(entry => new
            {
                providerId = entry.ProviderId,
                name = entry.Name,
                snapshot = entry.Snapshot
            }).ToList(),
            errors = discovery.Errors.Select(error => new
            {
                providerId = error.ProviderId,
                name = error.Name,
                errorCode = error.ErrorCode,
                error = error.Error
            }).ToList(),
            warnings = discovery.Warnings,
            guidance = new[]
            {
                "Only CPU, memory and storage are discovered by the built-in local provider. GPU details require a specialist resource provider; CPU-only development is valid.",
                "Use ai.deployment.guidance with concrete resource requirements to assess whether local hardware is sufficient.",
                "Be honest about training time and cost: explain which resource is the likely bottleneck for the proposed workload."
            }
        }, discovery.Warnings);
    }
}

internal sealed class DeploymentGuidanceCapability : AiCapabilityBase
{
    public override CapabilityDescriptor Describe() => new()
    {
        Id = CapabilityIds.DeploymentGuidance,
        Name = "Assess Deployment and Scaling Guidance",
        Description =
            "Compares stated compute requirements (CPU cores, memory, GPU count and memory, disk, accelerator backends) with actually discovered hardware and explains bottlenecks, " +
            "unknowns, practical next steps and which deployment providers are registered. Does not provision infrastructure. Use it to explain when local hardware is sufficient " +
            "and when external infrastructure becomes appropriate.",
        Tags = ["ai", "deployment", "scaling", "guidance", "hardware", "resources", "cost"],
        Categories = ["ai.development", "ai.development.fundamentals"],
        Inputs = ["resource-requirements"],
        Outputs = ["deployment-guidance"],
        Skills = ["ai-hardware-and-resources", "ai-artifacts-and-deployment", "ai-guided-development"],
        InputSchema = Schema("""
        {
          "type": "object",
          "properties": {
            "projectPath": { "type": "string", "description": "Optional AI project path used for project context and storage discovery." },
            "targetKind": { "type": "string", "description": "Optional deployment target kind to filter registered deployment providers." },
            "requirements": {
              "type": "object",
              "description": "Concrete compute requirements. Omit requirements to only inspect discovered hardware.",
              "properties": {
                "cpuCores": { "type": "integer" },
                "memoryBytes": { "type": "integer" },
                "gpuCount": { "type": "integer" },
                "gpuMemoryBytes": { "type": "integer" },
                "diskBytes": { "type": "integer" },
                "acceleratorBackends": { "type": "array", "items": { "type": "string" }, "examples": [["cuda"], ["metal"], ["cpu"]] },
                "notes": { "type": "string" }
              }
            }
          }
        }
        """),
        Permissions = []
    };

    protected override async Task<CapabilityResult> ExecuteCoreAsync(MlIntelligenceRuntime runtime, CapabilityInvocation invocation, CancellationToken cancellationToken)
    {
        string? projectId = null;
        string rootPath = runtime.Context.Project.RootPath;
        var projectPathArg = OptionalString(invocation, "projectPath");
        if (projectPathArg is not null)
        {
            var paths = runtime.Projects.ResolvePaths(projectPathArg);
            var project = await runtime.Projects.LoadAsync(paths, cancellationToken).ConfigureAwait(false);
            projectId = project.Id;
            rootPath = paths.RootPath;
        }

        var requirements = OptionalObject<AiResourceRequirements>(invocation, "requirements");
        if (requirements is not null)
        {
            ValidateRequirements(requirements);
        }

        var targetKind = OptionalString(invocation, "targetKind");
        var deploymentProviders = runtime.Extensions.GetAll<IAiDeploymentProvider>().ToList();
        var matchingProviders = targetKind is null
            ? deploymentProviders
            : deploymentProviders.Where(provider => provider.Targets.Contains(targetKind, StringComparer.OrdinalIgnoreCase)).ToList();

        var discovery = await runtime.Hardware.DiscoverAsync(rootPath, false, cancellationToken).ConfigureAwait(false);
        var assessment = HardwareService.Assess(requirements, discovery, matchingProviders);
        var notes = assessment.Notes.ToList();
        if (targetKind is not null && matchingProviders.Count == 0)
        {
            notes.Add($"No registered deployment provider supports target kind '{targetKind}'. The container does not provision cloud infrastructure; install a deployment integration to act on this target.");
        }

        return CapabilityResult.Ok(new
        {
            capturedAt = discovery.CapturedAt,
            projectId,
            projectPath = projectPathArg,
            targetKind,
            localSufficient = assessment.LocalSufficient,
            checks = assessment.Checks.Select(check => new
            {
                requirement = check.Requirement,
                required = check.Required,
                available = check.Available,
                status = check.Status,
                detail = check.Detail
            }).ToList(),
            limitingFactors = assessment.LimitingFactors,
            unknowns = assessment.Unknowns,
            recommendations = assessment.Recommendations,
            notes,
            deploymentProviders = matchingProviders.Select(provider => new
            {
                id = provider.Id,
                name = provider.Name,
                targets = provider.Targets,
                description = provider.Description
            }).ToList(),
            hardware = new
            {
                providers = discovery.Providers.Select(entry => new { providerId = entry.ProviderId, name = entry.Name, snapshot = entry.Snapshot }).ToList(),
                errors = discovery.Errors.Select(error => new { providerId = error.ProviderId, name = error.Name, errorCode = error.ErrorCode, error = error.Error }).ToList(),
                warnings = discovery.Warnings
            }
        }, discovery.Warnings);
    }

    private static void ValidateRequirements(AiResourceRequirements requirements)
    {
        if (requirements.CpuCores is < 0 || requirements.MemoryBytes is < 0 || requirements.GpuCount is < 0 ||
            requirements.GpuMemoryBytes is < 0 || requirements.DiskBytes is < 0)
        {
            throw new AiCapabilityException(AiErrorCodes.InvalidArguments, "Resource requirement values must be non-negative.");
        }
    }
}
