using AioMcp.MlIntelligence.Sdk;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AIO.Sdk.Skills;
using AIO.Sdk.Capabilities;
using AioMcp.MlIntelligence.Sdk.Abstractions;
using AioMcp.MlIntelligence.Sdk.Eventing;
using AioMcp.MlIntelligence.Sdk.Models;
using AioMcp.Plugins.MlIntelligence.Runtime;

namespace AioMcp.Plugins.MlIntelligence.Capabilities;

internal sealed class ProjectCreateCapability : AiCapabilityBase
{
    public override CapabilityDescriptor Describe() => new()
    {
        Id = CapabilityIds.ProjectCreate,
        Name = "Create AI Project",
        Description =
            "Scaffolds a structured AI project inside the current project root using a registered template (default 'foundations'), records its objective, " +
            "discipline and lifecycle stages in .aio-ai/project.json, and emits ai.project.created. Explain the objective and plan to the user first; " +
            "use ai.discipline.list to find specialist templates from installed sub-plugins.",
        Tags = ["ai", "project", "scaffold", "lifecycle", "create"],
        Categories = ["ai.development", "ai.development.fundamentals"],
        Inputs = ["project-request"],
        Outputs = ["ai-project"],
        Skills = ["ai-project-architecture", "ai-guided-development"],
        InputSchema = Schema("""
        {
          "type": "object",
          "required": ["name"],
          "properties": {
            "name": { "type": "string", "description": "Project name." },
            "description": { "type": "string", "description": "Short project description." },
            "objective": { "type": "string", "description": "Explicit objective, users and success criteria. Strongly recommended." },
            "disciplineId": { "type": "string", "default": "foundations", "description": "AI discipline identifier from ai.discipline.list." },
            "frameworkId": { "type": "string", "description": "Optional AI framework identifier from ai.framework.list (for example pytorch, tensorflow, onnx or a vendor framework). Ask the user which framework to use; omit only for a framework-agnostic project." },
            "templateId": { "type": "string", "default": "foundations", "description": "Project template identifier from ai.extension.list(kind='project-template')." },
            "path": { "type": "string", "default": ".", "description": "Directory for the AI project, relative to the current project root." },
            "tags": { "type": "array", "items": { "type": "string" } },
            "parameters": { "type": "object", "additionalProperties": { "type": "string" }, "description": "Template parameter values." },
            "customStages": { "type": "array", "items": { "type": "object", "properties": { "id": { "type": "string" }, "name": { "type": "string" }, "description": { "type": "string" }, "order": { "type": "integer" }, "optional": { "type": "boolean" } }, "required": ["id", "name"] } },
            "metadata": { "type": "object", "description": "Additional project metadata merged at the top level." }
          }
        }
        """),
        Permissions = [AioPermission.FileSystemRead, AioPermission.FileSystemWrite]
    };

    protected override async Task<CapabilityResult> ExecuteCoreAsync(MlIntelligenceRuntime runtime, CapabilityInvocation invocation, CancellationToken cancellationToken)
    {
        var name = RequireString(invocation, "name");
        var paths = runtime.Projects.ResolvePaths(invocation.GetStringArgument("path"));
        if (File.Exists(paths.ProjectFile))
        {
            throw new AiCapabilityException(
                AiErrorCodes.ProjectAlreadyExists,
                $"An AI project already exists at '{paths.RelativePath}'. Use ai.project.get to inspect it.");
        }

        var disciplineId = OptionalString(invocation, "disciplineId") ?? FoundationsDiscipline.Identifier;
        var discipline = runtime.GetDisciplines().FirstOrDefault(item => string.Equals(item.Id, disciplineId, StringComparison.OrdinalIgnoreCase));
        if (discipline is null)
        {
            var ids = string.Join(", ", runtime.GetDisciplines().Select(item => item.Id));
            throw new AiCapabilityException(
                AiErrorCodes.DisciplineNotFound,
                $"AI discipline '{disciplineId}' is not registered. Available disciplines: {ids}. Use ai.discipline.list to inspect registered disciplines; install and activate a specialist sub-plugin to add one.");
        }

        var requestedFrameworkId = OptionalString(invocation, "frameworkId");
        var framework = requestedFrameworkId is null ? null : runtime.ResolveFramework(requestedFrameworkId, discipline.Id);

        var templateId = OptionalString(invocation, "templateId") ?? FoundationsProjectTemplate.Identifier;
        var template = runtime.GetTemplates().FirstOrDefault(item => string.Equals(item.Id, templateId, StringComparison.OrdinalIgnoreCase));
        if (template is null || (template.DisciplineId != "*" && !string.Equals(template.DisciplineId, discipline.Id, StringComparison.OrdinalIgnoreCase)))
        {
            var available = runtime.GetTemplates()
                .Where(item => item.DisciplineId == "*" || string.Equals(item.DisciplineId, discipline.Id, StringComparison.OrdinalIgnoreCase))
                .Select(item => item.Id);
            throw new AiCapabilityException(
                AiErrorCodes.TemplateNotFound,
                $"Project template '{templateId}' is not available for discipline '{discipline.Id}'. Available templates: {string.Join(", ", available)}.");
        }

        var suppliedParameters = OptionalStringMap(invocation, "parameters");
        var parameters = new Dictionary<string, string>(suppliedParameters, StringComparer.Ordinal);
        foreach (var parameter in template.Parameters)
        {
            if (!parameters.ContainsKey(parameter.Name))
            {
                if (!string.IsNullOrEmpty(parameter.DefaultValue))
                {
                    parameters[parameter.Name] = parameter.DefaultValue!;
                }
                else if (parameter.Required)
                {
                    throw new AiCapabilityException(
                        AiErrorCodes.InvalidArguments,
                        $"Template '{template.Id}' requires parameter '{parameter.Name}': {parameter.Description}");
                }
            }
        }

        var projectId = AiIdentifiers.NewId("proj_");
        var objective = OptionalString(invocation, "objective") ?? "";
        var description = OptionalString(invocation, "description") ?? "";
        var request = new AiProjectTemplateRequest
        {
            ProjectId = projectId,
            Name = name,
            Description = description,
            Objective = objective,
            DisciplineId = discipline.Id,
            FrameworkId = framework?.Id,
            Parameters = parameters
        };

        AiProjectTemplatePlan plan;
        try
        {
            plan = template.Plan(request) ?? throw new InvalidOperationException("Template returned no plan.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            throw new AiCapabilityException(AiErrorCodes.ExecutionFailed, $"Project template '{template.Id}' failed to build a plan: {ex.Message}");
        }

        var defaultStageIds = AiProjectStages.GetDefaultDefinitions().Select(stage => stage.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var customStages = new List<AiProjectStageDefinition>();
        var warnings = new List<string>();

        if (invocation.TryGetArgument("customStages", out var customStagesElement) && customStagesElement.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null))
        {
            customStages.AddRange(StageParsing.Parse(customStagesElement, defaultStageIds, customStages, AiProjectStages.GetDefaultDefinitions().Count + 1, "customStages"));
        }

        customStages.AddRange(StageParsing.ParsePlanStages(plan.Stages, defaultStageIds, customStages, AiProjectStages.GetDefaultDefinitions().Count + customStages.Count + 1));

        var configuration = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var provider in runtime.Extensions.GetAll<IAiProjectProvider>().Where(item => MlIntelligenceRuntime.MatchesDiscipline(item.Disciplines, discipline.Id)))
        {
            IReadOnlyDictionary<string, JsonElement> providerDefaults;
            try
            {
                providerDefaults = provider.GetDefaultConfiguration(discipline.Id) ?? new Dictionary<string, JsonElement>();
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                warnings.Add($"Project provider '{provider.Id}' could not supply default configuration: {ex.Message}");
                continue;
            }

            foreach (var pair in providerDefaults)
            {
                configuration[pair.Key] = pair.Value.Clone();
            }
        }

        foreach (var pair in plan.Configuration)
        {
            configuration[pair.Key] = pair.Value.Clone();
        }

        var metadata = new Dictionary<string, JsonElement>(StringComparer.Ordinal)
        {
            ["configuration"] = JsonSerializer.SerializeToElement(configuration, AioJson.Options)
        };
        foreach (var pair in OptionalObjectMap(invocation, "metadata"))
        {
            metadata[pair.Key] = pair.Value;
        }

        var now = DateTimeOffset.UtcNow;
        var draft = new AiProject
        {
            Id = projectId,
            Name = name,
            Description = description,
            Objective = objective,
            DisciplineId = discipline.Id,
            FrameworkId = framework?.Id,
            TemplateId = template.Id,
            Status = AiProjectStatuses.Active,
            CurrentStageId = AiProjectStages.ProjectCreation,
            CompletedStageIds = [],
            CustomStages = customStages,
            Tags = OptionalStringList(invocation, "tags"),
            Metadata = metadata,
            CreatedAt = now,
            UpdatedAt = now
        };

        var validationWarnings = new List<string>();
        foreach (var provider in runtime.Extensions.GetAll<IAiProjectProvider>().Where(item => MlIntelligenceRuntime.MatchesDiscipline(item.Disciplines, discipline.Id)))
        {
            AiProjectValidationResult validation;
            try
            {
                validation = provider.Validate(draft);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                throw new AiCapabilityException(AiErrorCodes.ProviderFailed, $"Project provider '{provider.Id}' failed during validation: {ex.Message}");
            }

            if (!validation.IsValid)
            {
                throw new AiCapabilityException(
                    AiErrorCodes.ValidationFailed,
                    $"Project validation failed for provider '{provider.Id}': {string.Join(" ", validation.Errors)}");
            }

            validationWarnings.AddRange(validation.Warnings);
        }

        // Validate plan paths before creating anything so a bad template cannot leave a partial scaffold.
        var directories = AiProjectPaths.StandardDirectories
            .Select(directory => paths.ResolveInsideRoot(directory, "directories"))
            .ToList();
        foreach (var directory in plan.Directories)
        {
            directories.Add(paths.ResolveInsideRoot(directory, "plan.directories"));
        }

        var files = new List<(string FullPath, string RelativePath, AiTemplateFile File)>();
        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in plan.Files)
        {
            var full = paths.ResolveInsideRoot(file.Path, "plan.files.path");
            var relative = paths.ToRelative(full);
            if (relative == ".")
            {
                throw new AiCapabilityException(AiErrorCodes.ExecutionFailed, $"Template '{template.Id}' proposed an invalid file path '{file.Path}'.");
            }

            if (string.Equals(relative, ".aio-ai/project.json", StringComparison.OrdinalIgnoreCase))
            {
                throw new AiCapabilityException(AiErrorCodes.ExecutionFailed, $"Template '{template.Id}' may not write the reserved file '{relative}'.");
            }

            if (!seenPaths.Add(relative))
            {
                throw new AiCapabilityException(AiErrorCodes.ExecutionFailed, $"Template '{template.Id}' proposed duplicate file path '{relative}'.");
            }

            files.Add((full, relative, file));
        }

        Directory.CreateDirectory(paths.ControlDirectory);
        foreach (var directory in directories)
        {
            Directory.CreateDirectory(directory);
        }

        var createdFiles = new List<string>();
        var skippedFiles = new List<string>();
        foreach (var (fullPath, relative, file) in files)
        {
            if (File.Exists(fullPath) && !file.Overwrite)
            {
                skippedFiles.Add(relative);
                warnings.Add($"Kept existing file '{relative}'.");
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
            await File.WriteAllTextAsync(fullPath, file.Content, new UTF8Encoding(false), cancellationToken).ConfigureAwait(false);
            createdFiles.Add(relative);
        }

        await runtime.Projects.SaveAsync(paths, draft, cancellationToken).ConfigureAwait(false);

        await runtime.Events.PublishAsync(new AiProjectCreatedEvent
        {
            SourcePluginId = AiContainerSdkInfo.RootPluginId,
            ProjectId = draft.Id,
            ProjectName = draft.Name,
            Objective = draft.Objective,
            DisciplineId = draft.DisciplineId,
            FrameworkId = draft.FrameworkId,
            TemplateId = draft.TemplateId,
            Path = paths.RelativePath,
            StageIds = ProjectStore.GetStages(draft).Select(stage => stage.Id).ToList()
        }, paths.RootPath, cancellationToken).ConfigureAwait(false);

        var stages = ProjectStore.GetStages(draft);
        var compatibleFrameworks = runtime.GetFrameworks(discipline.Id);
        var guidance = new List<string>
        {
            "Explain the project objective, the chosen discipline and what the lifecycle stages mean before starting implementation.",
            "Record architectural decisions and configuration as the project advances with ai.project.update.",
            "Run ai.hardware.discover before choosing model size, batch size or training scale; explain hardware limits honestly.",
            "Load the skill for the current task (for example ai-project-architecture, ai-dataset-quality or ai-training-fundamentals) and the specialist discipline skills listed by ai.discipline.list."
        };
        if (framework is not null)
        {
            guidance.Add($"The project uses AI framework '{framework.Name}'. Explain why it fits the user's constraints, use ai.experiment.create with the same frameworkId, and load its specialist skills ({(framework.Skills.Count == 0 ? "none listed by the registration" : string.Join(", ", framework.Skills))}).");
        }
        else if (compatibleFrameworks.Count > 0)
        {
            guidance.Add($"No AI framework was chosen. Ask the user which framework to use from: {string.Join(", ", compatibleFrameworks.Select(item => item.Id))} (inspect them with ai.framework.list), then record the choice with ai.project.update frameworkId=...; otherwise keep the project framework-agnostic.");
        }
        else
        {
            guidance.Add("No AI frameworks are registered by installed plugins. The project is framework-agnostic; install a framework/vendor plugin if the user wants to use PyTorch, TensorFlow, ONNX or another runtime.");
        }

        return CapabilityResult.Ok(new
        {
            project = draft,
            stages,
            lifecycle = new
            {
                currentStageId = draft.CurrentStageId,
                completedStageIds = draft.CompletedStageIds,
                progressPercent = 0
            },
            path = paths.RelativePath,
            frameworkId = draft.FrameworkId,
            compatibleFrameworks = compatibleFrameworks.Select(item => item.Id).ToList(),
            createdFiles,
            skippedFiles,
            warnings = warnings.Concat(validationWarnings).Distinct(StringComparer.Ordinal).ToList(),
            notes = plan.Notes.Concat(warnings).Concat(validationWarnings).Distinct(StringComparer.Ordinal).ToList(),
            guidance
        }, warnings.Concat(validationWarnings).Distinct(StringComparer.Ordinal).ToList());
    }
}

internal sealed class ProjectGetCapability : AiCapabilityBase
{
    public override CapabilityDescriptor Describe() => new()
    {
        Id = CapabilityIds.ProjectGet,
        Name = "Get AI Project",
        Description = "Returns an AI project's definition, lifecycle stages and progress, plus counts and identifiers of its datasets, experiments, training jobs and artifacts.",
        Tags = ["ai", "project", "lifecycle", "inspect"],
        Categories = ["ai.development", "ai.development.fundamentals"],
        Inputs = ["project-path"],
        Outputs = ["ai-project"],
        Skills = ["ai-project-architecture"],
        InputSchema = Schema("""
        {
          "type": "object",
          "properties": {
            "projectPath": { "type": "string", "default": ".", "description": "AI project directory relative to the current project root." }
          }
        }
        """),
        Permissions = [AioPermission.FileSystemRead]
    };

    protected override async Task<CapabilityResult> ExecuteCoreAsync(MlIntelligenceRuntime runtime, CapabilityInvocation invocation, CancellationToken cancellationToken)
    {
        var paths = runtime.Projects.ResolvePaths(invocation.GetStringArgument("projectPath"));
        var project = await runtime.Projects.LoadAsync(paths, cancellationToken).ConfigureAwait(false);
        var stages = ProjectStore.GetStages(project);
        var completed = project.CompletedStageIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var datasets = await runtime.Datasets.ListAsync(paths, cancellationToken).ConfigureAwait(false);
        var experiments = await runtime.Experiments.ListAsync(paths, cancellationToken).ConfigureAwait(false);
        var artifacts = await runtime.Artifacts.ListAsync(paths, cancellationToken).ConfigureAwait(false);
        var jobs = await runtime.Jobs.ListAsync(paths, null, null, 200, cancellationToken).ConfigureAwait(false);
        var activeJobs = jobs.Where(job => !AiJobStates.IsTerminal(job.State)).Select(job => job.Definition.Id).ToList();
        var currentStage = stages.FirstOrDefault(stage => string.Equals(stage.Id, project.CurrentStageId, StringComparison.OrdinalIgnoreCase));

        return CapabilityResult.Ok(new
        {
            project,
            stages,
            lifecycle = new
            {
                currentStageId = project.CurrentStageId,
                currentStageName = currentStage?.Name ?? project.CurrentStageId,
                completedStageIds = project.CompletedStageIds,
                remainingStageIds = stages.Where(stage => !completed.Contains(stage.Id)).Select(stage => stage.Id).ToList(),
                progressPercent = stages.Count == 0 ? 0 : Math.Round(100.0 * stages.Count(stage => completed.Contains(stage.Id)) / stages.Count, 1)
            },
            path = paths.RelativePath,
            counts = new
            {
                datasets = datasets.Count,
                experiments = experiments.Count,
                jobs = jobs.Count,
                activeJobs = activeJobs.Count,
                artifacts = artifacts.Count
            },
            activeJobIds = activeJobs,
            datasetIds = datasets.Select(item => item.Id).ToList(),
            experimentIds = experiments.Select(item => item.Id).ToList()
        });
    }
}

internal sealed class ProjectUpdateCapability : AiCapabilityBase
{
    public override CapabilityDescriptor Describe() => new()
    {
        Id = CapabilityIds.ProjectUpdate,
        Name = "Update AI Project",
        Description =
            "Updates project metadata or lifecycle progress: rename, description, objective, discipline, status, tags, metadata/configuration merge, " +
            "adding custom stages, moving the current stage, completing a stage (advancing to the next incomplete stage) or reopening a completed stage. " +
            "Publishes ai.project.updated and ai.project.stage.changed.",
        Tags = ["ai", "project", "lifecycle", "update"],
        Categories = ["ai.development", "ai.development.fundamentals"],
        Inputs = ["project-update"],
        Outputs = ["ai-project"],
        Skills = ["ai-project-architecture"],
        InputSchema = Schema("""
        {
          "type": "object",
          "properties": {
            "projectPath": { "type": "string", "default": "." },
            "name": { "type": "string" },
            "description": { "type": "string" },
            "objective": { "type": "string" },
            "disciplineId": { "type": "string" },
            "frameworkId": { "type": "string", "description": "AI framework identifier from ai.framework.list. Must be compatible with the project discipline." },
            "status": { "type": "string", "enum": ["active", "archived", "completed"] },
            "tags": { "type": "array", "items": { "type": "string" }, "description": "Replaces the tag list." },
            "currentStageId": { "type": "string", "description": "Set the current stage directly." },
            "completeStageId": { "type": "string", "description": "Mark a stage complete; if it was current, advance to the next incomplete stage." },
            "reopenStageId": { "type": "string", "description": "Move a completed stage back to the current stage." },
            "addCustomStages": { "type": "array", "items": { "type": "object", "properties": { "id": { "type": "string" }, "name": { "type": "string" }, "description": { "type": "string" }, "order": { "type": "integer" }, "optional": { "type": "boolean" } }, "required": ["id", "name"] } },
            "configurationMerge": { "type": "object", "description": "Shallow-merged into metadata.configuration." },
            "metadataMerge": { "type": "object", "description": "Shallow-merged into top-level metadata." }
          }
        }
        """),
        Permissions = [AioPermission.FileSystemRead, AioPermission.FileSystemWrite]
    };

    protected override async Task<CapabilityResult> ExecuteCoreAsync(MlIntelligenceRuntime runtime, CapabilityInvocation invocation, CancellationToken cancellationToken)
    {
        var paths = runtime.Projects.ResolvePaths(invocation.GetStringArgument("projectPath"));
        var stageOperations = new[]
        {
            OptionalString(invocation, "currentStageId"),
            OptionalString(invocation, "completeStageId"),
            OptionalString(invocation, "reopenStageId")
        }.Count(value => value is not null);
        if (stageOperations > 1)
        {
            throw new AiCapabilityException(AiErrorCodes.InvalidArguments, "Specify at most one of 'currentStageId', 'completeStageId' or 'reopenStageId'.");
        }

        var name = OptionalString(invocation, "name");
        if (invocation.TryGetArgument("name", out _) && name is null)
        {
            throw new AiCapabilityException(AiErrorCodes.InvalidArguments, "Project name cannot be empty.");
        }

        var disciplineId = OptionalString(invocation, "disciplineId");
        if (disciplineId is not null && !runtime.GetDisciplines().Any(item => string.Equals(item.Id, disciplineId, StringComparison.OrdinalIgnoreCase)))
        {
            throw new AiCapabilityException(
                AiErrorCodes.DisciplineNotFound,
                $"AI discipline '{disciplineId}' is not registered. Available disciplines: {string.Join(", ", runtime.GetDisciplines().Select(item => item.Id))}. Use ai.discipline.list to inspect registered disciplines.");
        }

        var status = OptionalString(invocation, "status");
        if (status is not null)
        {
            status = RequireOneOf(status, AiProjectStatuses.All, "status");
        }

        var frameworkIdArg = OptionalString(invocation, "frameworkId");
        var tagsProvided = invocation.TryGetArgument("tags", out _);
        var tags = OptionalStringList(invocation, "tags");
        var configurationMerge = OptionalObjectMap(invocation, "configurationMerge");
        var metadataMerge = OptionalObjectMap(invocation, "metadataMerge");
        var currentStageArg = OptionalString(invocation, "currentStageId");
        var completeStageArg = OptionalString(invocation, "completeStageId");
        var reopenStageArg = OptionalString(invocation, "reopenStageId");
        var addStagesProvided = invocation.TryGetArgument("addCustomStages", out var addStagesElement) &&
                                addStagesElement.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null);

        var changedFields = new List<string>();
        var warnings = new List<string>();
        string? previousStageIdForEvent = null;
        string? newStageIdForEvent = null;
        IReadOnlyList<string>? completedForEvent = null;
        AiProject? updatedProject = null;

        updatedProject = await runtime.Projects.UpdateAsync(paths, existing =>
        {
            var project = existing;
            if (name is not null && !string.Equals(project.Name, name, StringComparison.Ordinal))
            {
                project = project with { Name = name };
                changedFields.Add("name");
            }

            if (OptionalString(invocation, "description") is { } description && !string.Equals(project.Description, description, StringComparison.Ordinal))
            {
                project = project with { Description = description };
                changedFields.Add("description");
            }

            if (OptionalString(invocation, "objective") is { } objective && !string.Equals(project.Objective, objective, StringComparison.Ordinal))
            {
                project = project with { Objective = objective };
                changedFields.Add("objective");
            }

            var previousDisciplineId = project.DisciplineId;
            if (disciplineId is not null && !string.Equals(project.DisciplineId, disciplineId, StringComparison.OrdinalIgnoreCase))
            {
                project = project with { DisciplineId = disciplineId };
                changedFields.Add("disciplineId");
            }

            var effectiveDiscipline = project.DisciplineId;
            if (frameworkIdArg is not null)
            {
                var framework = runtime.ResolveFramework(frameworkIdArg, effectiveDiscipline);
                if (!string.Equals(project.FrameworkId, framework.Id, StringComparison.OrdinalIgnoreCase))
                {
                    project = project with { FrameworkId = framework.Id };
                    changedFields.Add("frameworkId");
                }
            }
            else if (project.FrameworkId is not null &&
                     !string.Equals(previousDisciplineId, effectiveDiscipline, StringComparison.OrdinalIgnoreCase))
            {
                var currentFrameworkId = project.FrameworkId;
                var currentFramework = runtime.Extensions.Find<IAiFramework>(currentFrameworkId);
                if (currentFramework is null || !MlIntelligenceRuntime.MatchesDiscipline(currentFramework.Disciplines, effectiveDiscipline))
                {
                    project = project with { FrameworkId = null };
                    changedFields.Add("frameworkId");
                    warnings.Add($"Cleared framework '{currentFrameworkId}' because it does not support discipline '{effectiveDiscipline}'. Ask the user which compatible framework to use via ai.framework.list and set frameworkId.");
                }
            }

            if (status is not null && !string.Equals(project.Status, status, StringComparison.Ordinal))
            {
                project = project with { Status = status };
                changedFields.Add("status");
            }

            if (tagsProvided && !project.Tags.SequenceEqual(tags, StringComparer.Ordinal))
            {
                project = project with { Tags = tags };
                changedFields.Add("tags");
            }

            var defaultStageIds = AiProjectStages.GetDefaultDefinitions().Select(stage => stage.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var customStages = project.CustomStages.ToList();
            if (addStagesProvided)
            {
                var startingOrder = Math.Max(
                    defaultStageIds.Count,
                    customStages.Count == 0 ? 0 : customStages.Max(stage => stage.Order)) + 1;
                var added = StageParsing.Parse(addStagesElement, defaultStageIds, customStages, startingOrder, "addCustomStages");
                if (added.Count > 0)
                {
                    customStages.AddRange(added);
                    project = project with { CustomStages = customStages };
                    changedFields.Add("customStages");
                }
            }

            if (configurationMerge.Count > 0)
            {
                var merged = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
                if (project.Metadata.TryGetValue("configuration", out var existingConfig) && existingConfig.ValueKind == JsonValueKind.Object)
                {
                    foreach (var property in existingConfig.EnumerateObject())
                    {
                        merged[property.Name] = property.Value.Clone();
                    }
                }

                foreach (var pair in configurationMerge)
                {
                    merged[pair.Key] = pair.Value;
                }

                var metadata = project.Metadata.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
                metadata["configuration"] = JsonSerializer.SerializeToElement(merged, AioJson.Options);
                project = project with { Metadata = metadata };
                changedFields.Add("configuration");
            }

            if (metadataMerge.Count > 0)
            {
                var metadata = project.Metadata.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
                foreach (var pair in metadataMerge)
                {
                    if (pair.Key == "configuration")
                    {
                        warnings.Add("Use configurationMerge to update metadata.configuration; metadataMerge.configuration was ignored.");
                        continue;
                    }

                    metadata[pair.Key] = pair.Value;
                }

                project = project with { Metadata = metadata };
                changedFields.Add("metadata");
            }

            var stages = ProjectStore.GetStages(project);
            var stageById = stages.ToDictionary(stage => stage.Id, stage => stage, StringComparer.OrdinalIgnoreCase);
            var completed = project.CompletedStageIds.ToList();
            var current = project.CurrentStageId;
            var previous = current;

            if (completeStageArg is not null)
            {
                var stage = RequireStage(stageById, completeStageArg, "completeStageId");
                if (!completed.Contains(stage.Id, StringComparer.OrdinalIgnoreCase))
                {
                    completed.Add(stage.Id);
                    changedFields.Add("completedStageIds");
                }

                if (string.Equals(current, stage.Id, StringComparison.OrdinalIgnoreCase))
                {
                    var index = stages.ToList().FindIndex(item => string.Equals(item.Id, stage.Id, StringComparison.OrdinalIgnoreCase));
                    var next = stages.Skip(index + 1).FirstOrDefault(candidate => !completed.Contains(candidate.Id, StringComparer.OrdinalIgnoreCase))
                               ?? stages.LastOrDefault(candidate => !completed.Contains(candidate.Id, StringComparer.OrdinalIgnoreCase));
                    if (next is not null)
                    {
                        current = next.Id;
                    }
                }
            }
            else if (reopenStageArg is not null)
            {
                var stage = RequireStage(stageById, reopenStageArg, "reopenStageId");
                if (!completed.RemoveAll(item => string.Equals(item, stage.Id, StringComparison.OrdinalIgnoreCase)).Equals(0))
                {
                    changedFields.Add("completedStageIds");
                }
                else
                {
                    warnings.Add($"Stage '{stage.Id}' was not marked completed.");
                }

                current = stage.Id;
            }
            else if (currentStageArg is not null)
            {
                var stage = RequireStage(stageById, currentStageArg, "currentStageId");
                current = stage.Id;
            }

            if (!string.Equals(previous, current, StringComparison.OrdinalIgnoreCase) || !completed.SequenceEqual(project.CompletedStageIds, StringComparer.OrdinalIgnoreCase))
            {
                project = project with { CurrentStageId = current, CompletedStageIds = completed };
                if (!changedFields.Contains("currentStageId", StringComparer.Ordinal))
                {
                    changedFields.Add("currentStageId");
                }

                if (!changedFields.Contains("completedStageIds", StringComparer.Ordinal))
                {
                    changedFields.Add("completedStageIds");
                }

                if (!string.Equals(previous, current, StringComparison.OrdinalIgnoreCase))
                {
                    previousStageIdForEvent = previous;
                    newStageIdForEvent = current;
                    completedForEvent = completed.ToList();
                }
            }

            project = project with
            {
                CompletedStageIds = project.CompletedStageIds.Distinct(StringComparer.OrdinalIgnoreCase).ToList()
            };
            return project;
        }, cancellationToken).ConfigureAwait(false);

        if (changedFields.Count == 0)
        {
            warnings.Add("No project fields changed.");
        }

        if (previousStageIdForEvent is not null)
        {
            await runtime.Events.PublishAsync(new AiProjectStageChangedEvent
            {
                SourcePluginId = AiContainerSdkInfo.RootPluginId,
                ProjectId = updatedProject.Id,
                PreviousStageId = previousStageIdForEvent,
                CurrentStageId = newStageIdForEvent ?? updatedProject.CurrentStageId,
                CompletedStageIds = completedForEvent ?? updatedProject.CompletedStageIds
            }, paths.RootPath, cancellationToken).ConfigureAwait(false);
        }

        if (changedFields.Count > 0)
        {
            await runtime.Events.PublishAsync(new AiProjectUpdatedEvent
            {
                SourcePluginId = AiContainerSdkInfo.RootPluginId,
                ProjectId = updatedProject.Id,
                ChangedFields = changedFields,
                CurrentStageId = updatedProject.CurrentStageId
            }, paths.RootPath, cancellationToken).ConfigureAwait(false);
        }

        var allStages = ProjectStore.GetStages(updatedProject);
        var completedSet = updatedProject.CompletedStageIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return CapabilityResult.Ok(new
        {
            project = updatedProject,
            stages = allStages,
            lifecycle = new
            {
                currentStageId = updatedProject.CurrentStageId,
                completedStageIds = updatedProject.CompletedStageIds,
                nextStageId = allStages.SkipWhile(stage => !string.Equals(stage.Id, updatedProject.CurrentStageId, StringComparison.OrdinalIgnoreCase))
                    .Skip(1)
                    .FirstOrDefault(stage => !completedSet.Contains(stage.Id))?.Id,
                progressPercent = allStages.Count == 0 ? 0 : Math.Round(100.0 * allStages.Count(stage => completedSet.Contains(stage.Id)) / allStages.Count, 1)
            },
            changedFields,
            warnings
        }, warnings);
    }

    private static AiProjectStageDefinition RequireStage(
        IReadOnlyDictionary<string, AiProjectStageDefinition> stages,
        string stageId,
        string argumentName)
    {
        if (!stages.TryGetValue(stageId, out var stage))
        {
            throw new AiCapabilityException(
                AiErrorCodes.InvalidArguments,
                $"Stage '{stageId}' in '{argumentName}' is not defined for this project. Known stages: {string.Join(", ", stages.Keys)}.");
        }

        return stage;
    }
}

internal sealed class ProjectListCapability : AiCapabilityBase
{
    public override CapabilityDescriptor Describe() => new()
    {
        Id = CapabilityIds.ProjectList,
        Name = "List AI Projects",
        Description = "Lists AI projects found beneath the current project root (up to four directory levels), optionally filtered by status or discipline.",
        Tags = ["ai", "project", "list", "discover"],
        Categories = ["ai.development", "ai.development.fundamentals"],
        Inputs = ["project-path"],
        Outputs = ["ai-project-list"],
        InputSchema = Schema("""
        {
          "type": "object",
          "properties": {
            "status": { "type": "string", "enum": ["active", "archived", "completed"] },
            "disciplineId": { "type": "string" }
          }
        }
        """),
        Permissions = [AioPermission.FileSystemRead]
    };

    protected override async Task<CapabilityResult> ExecuteCoreAsync(MlIntelligenceRuntime runtime, CapabilityInvocation invocation, CancellationToken cancellationToken)
    {
        var status = OptionalString(invocation, "status");
        var disciplineId = OptionalString(invocation, "disciplineId");
        var projects = await runtime.Projects.ListAsync(cancellationToken).ConfigureAwait(false);
        var filtered = projects
            .Where(project => status is null || string.Equals(project.Status, status, StringComparison.OrdinalIgnoreCase))
            .Where(project => disciplineId is null || string.Equals(project.DisciplineId, disciplineId, StringComparison.OrdinalIgnoreCase))
            .ToList();

        return CapabilityResult.Ok(new { projects = filtered, count = filtered.Count });
    }
}

/// <summary>Shared parsing and validation for custom stage definitions.</summary>
internal static class StageParsing
{
    public static List<AiProjectStageDefinition> Parse(
        JsonElement element,
        IReadOnlySet<string> defaultStageIds,
        IReadOnlyList<AiProjectStageDefinition> existing,
        int startingOrder,
        string argumentName)
    {
        if (element.ValueKind != JsonValueKind.Array)
        {
            throw new AiCapabilityException(AiErrorCodes.InvalidArguments, $"Argument '{argumentName}' must be an array of stage objects.");
        }

        var result = new List<AiProjectStageDefinition>();
        var order = startingOrder;
        foreach (var item in element.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object)
            {
                throw new AiCapabilityException(AiErrorCodes.InvalidArguments, $"Every entry in '{argumentName}' must be a stage object.");
            }

            var id = ReadRequiredString(item, "id", argumentName);
            var name = ReadRequiredString(item, "name", argumentName);
            var description = item.TryGetProperty("description", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString() ?? "" : "";
            var stageOrder = item.TryGetProperty("order", out var o) && o.ValueKind == JsonValueKind.Number && o.TryGetInt32(out var parsedOrder)
                ? parsedOrder
                : order;
            var optional = !item.TryGetProperty("optional", out var opt) || opt.ValueKind != JsonValueKind.False;
            var stage = Validate(id, name, description, stageOrder, optional, defaultStageIds, existing.Concat(result));
            result.Add(stage);
            order = Math.Max(order, stageOrder) + 1;
        }

        return result;
    }

    public static List<AiProjectStageDefinition> ParsePlanStages(
        IReadOnlyList<AiProjectStageDefinition> planStages,
        IReadOnlySet<string> defaultStageIds,
        IReadOnlyList<AiProjectStageDefinition> existing,
        int startingOrder)
    {
        var result = new List<AiProjectStageDefinition>();
        var order = startingOrder;
        foreach (var stage in planStages)
        {
            var stageOrder = stage.Order > 0 ? stage.Order : order;
            result.Add(Validate(stage.Id, stage.Name, stage.Description, stageOrder, stage.Optional, defaultStageIds, existing.Concat(result)));
            order = Math.Max(order, stageOrder) + 1;
        }

        return result;
    }

    private static AiProjectStageDefinition Validate(
        string id,
        string name,
        string description,
        int order,
        bool optional,
        IReadOnlySet<string> defaultStageIds,
        IEnumerable<AiProjectStageDefinition> existing)
    {
        if (!AiIdentifiers.IsValidStageId(id))
        {
            throw new AiCapabilityException(
                AiErrorCodes.InvalidArguments,
                $"Stage id '{id}' is invalid. Use lowercase letters, digits and hyphens (1-64 characters), starting with a letter or digit.");
        }

        if (defaultStageIds.Contains(id) || existing.Any(stage => string.Equals(stage.Id, id, StringComparison.OrdinalIgnoreCase)))
        {
            throw new AiCapabilityException(AiErrorCodes.InvalidArguments, $"Stage id '{id}' is already defined for this project.");
        }

        if (order <= 0)
        {
            throw new AiCapabilityException(AiErrorCodes.InvalidArguments, $"Stage '{id}' order must be a positive integer.");
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            throw new AiCapabilityException(AiErrorCodes.InvalidArguments, $"Stage '{id}' requires a non-empty name.");
        }

        return new AiProjectStageDefinition
        {
            Id = id,
            Name = name.Trim(),
            Description = description.Trim(),
            Order = order,
            Optional = optional
        };
    }

    private static string ReadRequiredString(JsonElement item, string property, string argumentName)
    {
        if (!item.TryGetProperty(property, out var value) || value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString()))
        {
            throw new AiCapabilityException(AiErrorCodes.InvalidArguments, $"Every stage in '{argumentName}' requires a non-empty string '{property}'.");
        }

        return value.GetString()!.Trim();
    }
}
