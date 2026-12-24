using System.Text.Json;
using AioMcp.MlIntelligence.Sdk.Models;

namespace AioMcp.Plugins.MlIntelligence.Runtime;

/// <summary>Reads and writes the AI project metadata file at <c>.aio-ai/project.json</c>.</summary>
internal sealed class ProjectStore
{
    private static readonly HashSet<string> SkippedDirectories = new(StringComparer.OrdinalIgnoreCase)
    {
        "bin", "obj", "node_modules", ".git", ".idea", ".vs", ".aio-ai", "dist", "artifacts", "checkpoints", "runs", "experiments"
    };

    private readonly IPluginContext _context;
    private readonly KeyedLock _locks = new();

    public ProjectStore(IPluginContext context) => _context = context;

    /// <summary>Resolves a project path argument to an AI project path set inside the current AIO project.</summary>
    public AiProjectPaths ResolvePaths(string? projectPath)
    {
        var raw = string.IsNullOrWhiteSpace(projectPath) ? "." : projectPath.Trim();
        string full;
        try
        {
            full = _context.Project.ResolvePath(raw);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new AiCapabilityException(
                AiErrorCodes.PathOutsideProject,
                $"Project path '{raw}' resolves outside the current project root '{_context.Project.RootPath}'. {ex.Message}");
        }
        catch (ArgumentException ex)
        {
            throw new AiCapabilityException(AiErrorCodes.InvalidArguments, $"Project path '{raw}' is not valid: {ex.Message}");
        }

        var relative = Path.GetRelativePath(_context.Project.RootPath, full).Replace('\\', '/');
        return new AiProjectPaths(full, relative);
    }

    /// <summary>Loads a project or throws a structured <c>project_not_found</c> error.</summary>
    public async Task<AiProject> LoadAsync(AiProjectPaths paths, CancellationToken cancellationToken)
    {
        using var lease = await _locks.AcquireAsync(paths.ProjectFile, cancellationToken).ConfigureAwait(false);
        return await LoadUnlockedAsync(paths, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Loads a project when present, returning <see langword="null"/> otherwise.</summary>
    public async Task<AiProject?> TryLoadAsync(AiProjectPaths paths, CancellationToken cancellationToken)
    {
        using var lease = await _locks.AcquireAsync(paths.ProjectFile, cancellationToken).ConfigureAwait(false);
        return await AtomicFile.ReadJsonAsync<AiProject>(paths.ProjectFile, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Persists a project record atomically.</summary>
    public async Task SaveAsync(AiProjectPaths paths, AiProject project, CancellationToken cancellationToken)
    {
        using var lease = await _locks.AcquireAsync(paths.ProjectFile, cancellationToken).ConfigureAwait(false);
        await AtomicFile.WriteJsonAsync(paths.ProjectFile, project, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Atomically applies an update to a stored project and refreshes <see cref="AiProject.UpdatedAt"/>.</summary>
    public async Task<AiProject> UpdateAsync(AiProjectPaths paths, Func<AiProject, AiProject> update, CancellationToken cancellationToken)
    {
        using var lease = await _locks.AcquireAsync(paths.ProjectFile, cancellationToken).ConfigureAwait(false);
        var existing = await LoadUnlockedAsync(paths, cancellationToken).ConfigureAwait(false);
        var updated = update(existing) with { UpdatedAt = DateTimeOffset.UtcNow };
        await AtomicFile.WriteJsonAsync(paths.ProjectFile, updated, cancellationToken).ConfigureAwait(false);
        return updated;
    }

    /// <summary>Finds AI projects beneath the current AIO project root up to a bounded depth.</summary>
    public Task<IReadOnlyList<AiProjectSummary>> ListAsync(CancellationToken cancellationToken)
    {
        var root = _context.Project.RootPath;
        var results = new List<AiProjectSummary>();
        var queue = new Queue<(string Directory, int Depth)>();
        queue.Enqueue((root, 0));

        while (queue.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (directory, depth) = queue.Dequeue();
            var projectFile = Path.Combine(directory, AiProjectPaths.ControlDirectoryName, "project.json");
            if (File.Exists(projectFile))
            {
                try
                {
                    var project = JsonSerializer.Deserialize<AiProject>(File.ReadAllText(projectFile), AioJson.Options);
                    if (project is not null && !string.IsNullOrWhiteSpace(project.Id))
                    {
                        var relative = Path.GetRelativePath(root, directory).Replace('\\', '/');
                        results.Add(new AiProjectSummary
                        {
                            Id = project.Id,
                            Name = project.Name,
                            Objective = project.Objective,
                            DisciplineId = project.DisciplineId,
                            FrameworkId = project.FrameworkId,
                            CurrentStageId = project.CurrentStageId,
                            Status = project.Status,
                            Path = string.IsNullOrWhiteSpace(relative) ? "." : relative,
                            UpdatedAt = project.UpdatedAt
                        });
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
                {
                    // Unreadable or partially written projects are skipped rather than failing the listing.
                }
            }

            if (depth >= 4)
            {
                continue;
            }

            string[] children;
            try
            {
                children = Directory.GetDirectories(directory);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            foreach (var child in children)
            {
                var name = Path.GetFileName(child);
                if (string.IsNullOrEmpty(name) || name.StartsWith('.') || SkippedDirectories.Contains(name))
                {
                    continue;
                }

                queue.Enqueue((child, depth + 1));
            }
        }

        IReadOnlyList<AiProjectSummary> ordered = results
            .OrderByDescending(item => item.UpdatedAt)
            .ThenBy(item => item.Path, StringComparer.Ordinal)
            .ToList();
        return Task.FromResult(ordered);
    }

    /// <summary>Returns the ordered lifecycle stages for a project: defaults followed by custom stages.</summary>
    public static IReadOnlyList<AiProjectStageDefinition> GetStages(AiProject project)
    {
        var custom = project.CustomStages ?? [];
        return AiProjectStages.GetDefaultDefinitions()
            .Concat(custom)
            .OrderBy(stage => stage.Order)
            .ThenBy(stage => stage.Id, StringComparer.Ordinal)
            .ToList();
    }

    private async Task<AiProject> LoadUnlockedAsync(AiProjectPaths paths, CancellationToken cancellationToken)
    {
        var project = await AtomicFile.ReadJsonAsync<AiProject>(paths.ProjectFile, cancellationToken).ConfigureAwait(false);
        if (project is null || string.IsNullOrWhiteSpace(project.Id) || string.IsNullOrWhiteSpace(project.Name))
        {
            throw new AiCapabilityException(
                AiErrorCodes.ProjectNotFound,
                $"No valid AI project metadata was found at '{paths.RelativePath}/.aio-ai/project.json'. Create a project with ai.project.create first.");
        }

        return project;
    }
}
