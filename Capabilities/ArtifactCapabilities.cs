using AioMcp.MlIntelligence.Sdk;
using AIO.Sdk.Capabilities;
using AioMcp.MlIntelligence.Sdk.Models;
using AioMcp.Plugins.MlIntelligence.Runtime;

namespace AioMcp.Plugins.MlIntelligence.Capabilities;

internal sealed class ArtifactRegisterCapability : AiCapabilityBase
{
    public override CapabilityDescriptor Describe() => new()
    {
        Id = CapabilityIds.ArtifactRegister,
        Name = "Register Model Artifact",
        Description =
            "Registers a model artifact (checkpoint, final model, tokenizer, configuration, evaluation report, exported model, training log, ...) stored under the AI project root, " +
            "associating it with the project and optionally an experiment and training job. Uses a registered specialist artifact provider when one handles the kind, otherwise the built-in local provider. " +
            "Emits ai.artifact.registered.",
        Tags = ["ai", "artifact", "model", "checkpoint", "register", "provenance"],
        Categories = ["ai.development", "ai.development.fundamentals"],
        Inputs = ["artifact-registration"],
        Outputs = ["model-artifact"],
        Skills = ["ai-artifacts-and-deployment"],
        InputSchema = Schema("""
        {
          "type": "object",
          "required": ["kind", "path"],
          "properties": {
            "projectPath": { "type": "string", "default": "." },
            "kind": { "type": "string", "description": "Artifact kind: checkpoint, model-weights, final-model, tokenizer, model-configuration, evaluation-report, exported-model, training-log, intermediate, other, or a specialist kind.", "examples": ["final-model", "checkpoint", "tokenizer", "evaluation-report"] },
            "path": { "type": "string", "description": "File or directory path relative to the AI project root. It must already exist." },
            "name": { "type": "string" },
            "format": { "type": "string", "description": "Format or convention, for example safetensors, onnx or directory-bundle." },
            "experimentId": { "type": "string" },
            "jobId": { "type": "string", "description": "Training job that produced the artifact. Defaults experimentId from the job when omitted." },
            "notes": { "type": "string" },
            "metadata": { "type": "object" }
          }
        }
        """),
        Permissions = [AioPermission.FileSystemRead, AioPermission.FileSystemWrite]
    };

    protected override async Task<CapabilityResult> ExecuteCoreAsync(MlIntelligenceRuntime runtime, CapabilityInvocation invocation, CancellationToken cancellationToken)
    {
        var paths = runtime.Projects.ResolvePaths(invocation.GetStringArgument("projectPath"));
        var project = await runtime.Projects.LoadAsync(paths, cancellationToken).ConfigureAwait(false);
        var kind = RequireString(invocation, "kind");
        if (kind.Length > 80)
        {
            throw new AiCapabilityException(AiErrorCodes.InvalidArguments, "Argument 'kind' must be 80 characters or fewer.");
        }

        var path = RequireString(invocation, "path");
        var experimentId = OptionalString(invocation, "experimentId");
        var jobId = OptionalString(invocation, "jobId");

        if (jobId is not null)
        {
            AiIdentifiers.RequireSafeId(jobId, "jobId");
            var job = await runtime.Jobs.GetAsync(paths, jobId, cancellationToken).ConfigureAwait(false);
            var jobExperimentId = job.Definition.ExperimentId;
            if (experimentId is not null && !string.Equals(experimentId, jobExperimentId, StringComparison.OrdinalIgnoreCase))
            {
                throw new AiCapabilityException(
                    AiErrorCodes.InvalidArguments,
                    $"Training job '{jobId}' belongs to experiment '{jobExperimentId}', not '{experimentId}'.");
            }

            experimentId ??= jobExperimentId;
        }

        if (experimentId is not null)
        {
            var experiment = await runtime.Experiments.TryLoadAsync(paths, experimentId, cancellationToken).ConfigureAwait(false);
            if (experiment is null)
            {
                throw new AiCapabilityException(
                    AiErrorCodes.ExperimentNotFound,
                    $"Experiment '{experimentId}' was not found in project '{paths.RelativePath}'. Use ai.experiment.list to see experiments.");
            }
        }

        var registration = new AiModelArtifactRegistration
        {
            Kind = kind,
            Path = path,
            Name = OptionalString(invocation, "name"),
            Format = OptionalString(invocation, "format"),
            Notes = OptionalString(invocation, "notes"),
            Metadata = OptionalObjectMap(invocation, "metadata")
        };

        var artifact = await runtime.Artifacts.RegisterAsync(paths, project.Id, registration, experimentId, jobId, cancellationToken).ConfigureAwait(false);
        if (experimentId is not null)
        {
            await runtime.Experiments.UpdateAsync(paths, experimentId, existing => existing with
            {
                ArtifactIds = existing.ArtifactIds.Contains(artifact.Id, StringComparer.OrdinalIgnoreCase)
                    ? existing.ArtifactIds
                    : existing.ArtifactIds.Append(artifact.Id).ToList()
            }, cancellationToken).ConfigureAwait(false);
        }

        return CapabilityResult.Ok(new { artifact, projectId = project.Id });
    }
}

internal sealed class ArtifactListCapability : AiCapabilityBase
{
    public override CapabilityDescriptor Describe() => new()
    {
        Id = CapabilityIds.ArtifactList,
        Name = "List Model Artifacts",
        Description = "Lists registered model artifacts for an AI project, optionally filtered by experiment, training job or kind.",
        Tags = ["ai", "artifact", "model", "checkpoint", "list"],
        Categories = ["ai.development", "ai.development.fundamentals"],
        Inputs = ["project-path"],
        Outputs = ["artifact-list"],
        InputSchema = Schema("""
        {
          "type": "object",
          "properties": {
            "projectPath": { "type": "string", "default": "." },
            "experimentId": { "type": "string" },
            "jobId": { "type": "string" },
            "kind": { "type": "string" }
          }
        }
        """),
        Permissions = [AioPermission.FileSystemRead]
    };

    protected override async Task<CapabilityResult> ExecuteCoreAsync(MlIntelligenceRuntime runtime, CapabilityInvocation invocation, CancellationToken cancellationToken)
    {
        var paths = runtime.Projects.ResolvePaths(invocation.GetStringArgument("projectPath"));
        var project = await runtime.Projects.LoadAsync(paths, cancellationToken).ConfigureAwait(false);
        var experimentId = OptionalString(invocation, "experimentId");
        var jobId = OptionalString(invocation, "jobId");
        var kind = OptionalString(invocation, "kind");
        var all = await runtime.Artifacts.ListAsync(paths, cancellationToken).ConfigureAwait(false);
        var artifacts = all
            .Where(item => experimentId is null || string.Equals(item.ExperimentId, experimentId, StringComparison.OrdinalIgnoreCase))
            .Where(item => jobId is null || string.Equals(item.TrainingJobId, jobId, StringComparison.OrdinalIgnoreCase))
            .Where(item => kind is null || string.Equals(item.Kind, kind, StringComparison.OrdinalIgnoreCase))
            .ToList();
        return CapabilityResult.Ok(new { projectId = project.Id, artifacts, count = artifacts.Count });
    }
}
