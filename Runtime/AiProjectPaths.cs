using System.Text;
using System.Text.Json;
using AioMcp.MlIntelligence.Sdk.Models;

namespace AioMcp.Plugins.MlIntelligence.Runtime;

/// <summary>Describes the standard on-disk layout of an AI project under <c>.aio-ai/</c>.</summary>
internal sealed class AiProjectPaths
{
    public const string ControlDirectoryName = ".aio-ai";

    public AiProjectPaths(string rootPath, string relativePath)
    {
        RootPath = Path.GetFullPath(rootPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (RootPath.Length == 0)
        {
            RootPath = Path.GetPathRoot(Path.GetFullPath(rootPath)) ?? rootPath;
        }

        RelativePath = relativePath;
    }

    /// <summary>Gets the absolute AI project root.</summary>
    public string RootPath { get; }

    /// <summary>Gets the project path relative to the current AIO project root, for messages and output.</summary>
    public string RelativePath { get; }

    public string ControlDirectory => Path.Combine(RootPath, ControlDirectoryName);

    public string ProjectFile => Path.Combine(ControlDirectory, "project.json");

    public string DatasetsDirectory => Path.Combine(ControlDirectory, "datasets");

    public string DatasetsIndexFile => Path.Combine(DatasetsDirectory, "index.json");

    public string ExperimentsDirectory => Path.Combine(ControlDirectory, "experiments");

    public string RunsDirectory => Path.Combine(ControlDirectory, "runs");

    public string ArtifactsDirectory => Path.Combine(ControlDirectory, "artifacts");

    public string ArtifactsIndexFile => Path.Combine(ArtifactsDirectory, "index.json");

    public string CheckpointsDirectory => Path.Combine(ControlDirectory, "checkpoints");

    public string TelemetryDirectory => Path.Combine(ControlDirectory, "telemetry");

    public string EventsFile => Path.Combine(TelemetryDirectory, "events.jsonl");

    public string ExperimentFile(string experimentId) =>
        Path.Combine(ExperimentsDirectory, AiIdentifiers.RequireSafeId(experimentId, "experimentId") + ".json");

    public string RunDirectory(string jobId) =>
        Path.Combine(RunsDirectory, AiIdentifiers.RequireSafeId(jobId, "jobId"));

    public string JobFile(string jobId) => Path.Combine(RunDirectory(jobId), "job.json");

    public string TelemetryFile(string jobId) => Path.Combine(RunDirectory(jobId), "telemetry.jsonl");

    /// <summary>Resolves a path relative to the AI project root and rejects any escape from the root.</summary>
    public string ResolveInsideRoot(string relativePath, string argumentName)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
        {
            throw new AiCapabilityException(
                AiErrorCodes.InvalidArguments,
                $"Argument '{argumentName}' must be a non-empty path relative to the AI project root.");
        }

        var trimmed = relativePath.Trim();
        if (Path.IsPathRooted(trimmed) || trimmed.StartsWith('~'))
        {
            throw new AiCapabilityException(
                AiErrorCodes.InvalidArguments,
                $"Argument '{argumentName}' must be a path relative to the AI project root, not '{relativePath}'.");
        }

        string full;
        try
        {
            full = Path.GetFullPath(Path.Combine(RootPath, trimmed));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new AiCapabilityException(AiErrorCodes.InvalidArguments, $"Argument '{argumentName}' is not a valid path: {ex.Message}");
        }

        var rootWithSeparator = RootPath + Path.DirectorySeparatorChar;
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!string.Equals(full.TrimEnd(Path.DirectorySeparatorChar), RootPath, comparison) &&
            !full.StartsWith(rootWithSeparator, comparison))
        {
            throw new AiCapabilityException(
                AiErrorCodes.InvalidArguments,
                $"Argument '{argumentName}' escapes the AI project root. Use a path inside '{RelativePath}'.");
        }

        return full;
    }

    /// <summary>Converts an absolute path inside the project to a forward-slash relative path.</summary>
    public string ToRelative(string fullPath)
    {
        var full = Path.GetFullPath(fullPath);
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (string.Equals(full.TrimEnd(Path.DirectorySeparatorChar), RootPath, comparison))
        {
            return ".";
        }

        return Path.GetRelativePath(RootPath, full).Replace('\\', '/');
    }

    /// <summary>Normalizes a user-supplied project-relative path to a forward-slash relative path.</summary>
    public string NormalizeRelative(string relativePath, string argumentName)
    {
        var full = ResolveInsideRoot(relativePath, argumentName);
        var relative = ToRelative(full);
        if (relative == ".")
        {
            throw new AiCapabilityException(AiErrorCodes.InvalidArguments, $"Argument '{argumentName}' must name a file or directory inside the AI project, not the project root itself.");
        }

        return relative;
    }

    /// <summary>Returns true when the path exists relative to the AI project root.</summary>
    public bool FileExists(string relativePath) => File.Exists(Path.Combine(RootPath, relativePath));

    /// <summary>Standard directories created for every AI project.</summary>
    public static IReadOnlyList<string> StandardDirectories { get; } =
    [
        ".aio-ai",
        ".aio-ai/experiments",
        ".aio-ai/runs",
        ".aio-ai/artifacts",
        ".aio-ai/datasets",
        ".aio-ai/checkpoints",
        ".aio-ai/telemetry",
        "src",
        "tests",
        "configuration"
    ];
}

/// <summary>File helpers that make metadata updates atomic and appends serialized.</summary>
internal static class AtomicFile
{
    private static readonly SemaphoreSlim AppendGate = new(1, 1);

    /// <summary>Writes a file atomically by writing a unique temp file and moving it into place.</summary>
    public static async Task WriteAllTextAsync(string path, string content, CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(directory);
        var temp = path + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            await File.WriteAllTextAsync(temp, content, new UTF8Encoding(false), cancellationToken).ConfigureAwait(false);
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp))
            {
                try { File.Delete(temp); } catch (IOException) { }
            }
        }
    }

    /// <summary>Appends one line to a JSONL file with cross-thread serialization.</summary>
    public static async Task AppendLineAsync(string path, string line, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await AppendGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await File.AppendAllTextAsync(path, line + "\n", new UTF8Encoding(false), cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            AppendGate.Release();
        }
    }

    /// <summary>Reads a JSON file or returns <see langword="null"/> when it does not exist.</summary>
    public static async Task<T?> ReadJsonAsync<T>(string path, CancellationToken cancellationToken)
        where T : class
    {
        if (!File.Exists(path))
        {
            return null;
        }

        var text = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
        return JsonSerializer.Deserialize<T>(text, AioJson.Options);
    }

    /// <summary>Atomically writes an indented JSON file.</summary>
    public static Task WriteJsonAsync<T>(string path, T value, CancellationToken cancellationToken) =>
        WriteAllTextAsync(path, JsonSerializer.Serialize(value, AioJson.IndentedOptions) + "\n", cancellationToken);
}

/// <summary>Simple async mutex keyed by string, with entries reclaimed when unused.</summary>
internal sealed class KeyedLock
{
    private readonly object _gate = new();
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    public async Task<IDisposable> AcquireAsync(string key, CancellationToken cancellationToken)
    {
        Entry entry;
        lock (_gate)
        {
            if (!_entries.TryGetValue(key, out entry!))
            {
                entry = new Entry();
                _entries[key] = entry;
            }

            entry.References++;
        }

        try
        {
            await entry.Semaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            ReleaseReference(key, entry);
            throw;
        }

        return new Releaser(this, key, entry);
    }

    private void Release(string key, Entry entry)
    {
        entry.Semaphore.Release();
        ReleaseReference(key, entry);
    }

    private void ReleaseReference(string key, Entry entry)
    {
        lock (_gate)
        {
            entry.References--;
            if (entry.References == 0 && _entries.TryGetValue(key, out var current) && ReferenceEquals(current, entry))
            {
                _entries.Remove(key);
            }
        }
    }

    private sealed class Entry
    {
        public SemaphoreSlim Semaphore { get; } = new(1, 1);
        public int References { get; set; }
    }

    private sealed class Releaser(KeyedLock owner, string key, Entry entry) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                owner.Release(key, entry);
            }
        }
    }
}
