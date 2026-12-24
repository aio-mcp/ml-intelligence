using System.Reflection;
using System.Text;
using AioMcp.MlIntelligence.Sdk;
using AioMcp.MlIntelligence.Sdk.Eventing;
using AioMcp.Plugins.MlIntelligence;
using AioMcp.Plugins.MlIntelligence.Runtime;

namespace AioMcp.Plugins.MlIntelligence.Tests;

internal sealed class TestProjectContext : IProjectContext
{
    public TestProjectContext(string rootPath)
    {
        RootPath = Path.GetFullPath(rootPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        Name = Path.GetFileName(RootPath);
    }

    public string RootPath { get; }
    public string Name { get; }
    public string? ConfigPath => null;

    public string ResolvePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("A path is required.", nameof(path));
        }

        var full = Path.IsPathRooted(path)
            ? Path.GetFullPath(path)
            : Path.GetFullPath(Path.Combine(RootPath, path));
        if (!IsPathWithinProject(full))
        {
            throw new UnauthorizedAccessException($"Path '{path}' resolves outside the project root '{RootPath}'.");
        }

        return full;
    }

    public bool IsPathWithinProject(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        var full = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var root = RootPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return string.Equals(full, root, comparison) || full.StartsWith(root + Path.DirectorySeparatorChar, comparison);
    }
}

internal sealed class TestLogger : IPluginLogger
{
    private readonly object _gate = new();
    private readonly List<string> _lines = [];

    public IReadOnlyList<string> Lines
    {
        get { lock (_gate) { return _lines.ToList(); } }
    }

    public void Debug(string message) => Add("debug", message);
    public void Info(string message) => Add("info", message);
    public void Warn(string message) => Add("warn", message);
    public void Error(string message, Exception? exception = null) => Add("error", exception is null ? message : $"{message} {exception.Message}");

    private void Add(string level, string message)
    {
        lock (_gate)
        {
            _lines.Add($"{level}: {message}");
        }
    }
}

internal sealed class TestPluginStorage(string root) : IPluginStorage
{
    public string RootPath { get; } = root;

    public string GetPath(string relativePath) => Path.Combine(RootPath, relativePath);

    public bool Exists(string relativePath) => File.Exists(GetPath(relativePath)) || Directory.Exists(GetPath(relativePath));

    public async Task<string?> ReadTextAsync(string relativePath, CancellationToken cancellationToken = default) =>
        File.Exists(GetPath(relativePath)) ? await File.ReadAllTextAsync(GetPath(relativePath), cancellationToken) : null;

    public async Task WriteTextAsync(string relativePath, string content, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(GetPath(relativePath))!);
        await File.WriteAllTextAsync(GetPath(relativePath), content, Encoding.UTF8, cancellationToken);
    }

    public Task<byte[]?> ReadBytesAsync(string relativePath, CancellationToken cancellationToken = default) =>
        Task.FromResult<byte[]?>(File.Exists(GetPath(relativePath)) ? File.ReadAllBytes(GetPath(relativePath)) : null);

    public async Task WriteBytesAsync(string relativePath, byte[] content, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(GetPath(relativePath))!);
        await File.WriteAllBytesAsync(GetPath(relativePath), content, cancellationToken);
    }

    public async Task<T?> ReadJsonAsync<T>(string relativePath, CancellationToken cancellationToken = default)
    {
        var text = await ReadTextAsync(relativePath, cancellationToken);
        return text is null ? default : JsonSerializer.Deserialize<T>(text, AioJson.Options);
    }

    public Task WriteJsonAsync<T>(string relativePath, T value, CancellationToken cancellationToken = default) =>
        WriteTextAsync(relativePath, JsonSerializer.Serialize(value, AioJson.IndentedOptions), cancellationToken);

    public IReadOnlyList<string> EnumerateFiles(string searchPattern = "*", bool recursive = true) =>
        Directory.Exists(RootPath)
            ? Directory.GetFiles(RootPath, searchPattern, recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly)
            : [];

    public bool Delete(string relativePath)
    {
        var path = GetPath(relativePath);
        if (File.Exists(path))
        {
            File.Delete(path);
            return true;
        }

        if (Directory.Exists(path))
        {
            Directory.Delete(path, true);
            return true;
        }

        return false;
    }
}

internal sealed class TestPluginContext : IPluginContext
{
    public TestPluginContext(string projectRoot, IEventBus events)
    {
        Project = new TestProjectContext(projectRoot);
        Events = events;
        Storage = new TestPluginStorage(Path.Combine(Path.GetTempPath(), "aio-ml-plugin-storage", Guid.NewGuid().ToString("N")));
    }

    public string PluginId => "aio.ml-intelligence";
    public IPluginStorage Storage { get; }
    public TestLogger TestLogger { get; } = new();
    public IPluginLogger Logger => TestLogger;
    public IProjectContext Project { get; }
    public JsonElement Configuration => AioJson.EmptyObject();
    public IEventBus Events { get; }
    public bool HasPermission(AioPermission permission) => true;
}

internal sealed class TestExecutionContext(IProjectContext project) : IExecutionContext
{
    private readonly Dictionary<string, JsonNode?> _values = new(StringComparer.Ordinal);
    public string ExecutionId { get; } = "exec_test_" + Guid.NewGuid().ToString("N");
    public string TaskId { get; } = "task_test";
    public string? ParentExecutionId => null;
    public IProjectContext Project { get; } = project;
    public void ReportProgress(double percent, string? message = null) { }
    public void SetValue(string key, JsonNode? value) => _values[key] = value;
    public bool TryGetValue(string key, out JsonNode? value) => _values.TryGetValue(key, out value);
    public IReadOnlyDictionary<string, JsonNode?> SnapshotValues() => new Dictionary<string, JsonNode?>(_values);
    public Task<CapabilityResult> InvokeAsync(string capabilityId, JsonElement? arguments = null, CancellationToken cancellationToken = default) =>
        Task.FromResult(CapabilityResult.Fail("Child capability invocation is not used in these tests.", "not_supported"));
}

/// <summary>
/// End-to-end test harness: creates an isolated project root, a private extension registry, a private
/// event bus, activates the root plugin and provides typed capability invocation plus event capture.
/// </summary>
internal sealed class AiTestHarness : IAsyncDisposable
{
    private readonly PluginBuilder _builder = new();
    private readonly List<IDisposable> _subscriptions = [];
    private readonly object _eventsGate = new();
    private readonly List<IAioEvent> _events = [];
    private readonly MlIntelligencePlugin _plugin;
    private int _executionCounter;
    private bool _initialised;
    private bool _deactivated;

    private AiTestHarness(string rootPath, bool initialise, IAiExtensionRegistry? registry = null)
    {
        RootPath = rootPath;
        Bus = new InMemoryEventBus();
        _registry = registry ?? new AiExtensionRegistry();
        Context = new TestPluginContext(rootPath, Bus);
        _plugin = new MlIntelligencePlugin(_registry);
        _plugin.Configure(_builder);
        SubscribeToAllSdkEvents();
        if (initialise)
        {
            InitializeAsync().GetAwaiter().GetResult();
        }
    }

    public async Task InitializeAsync()
    {
        if (_initialised)
        {
            return;
        }

        await _plugin.InitializeAsync(Context, CancellationToken.None);
        _initialised = true;
    }

    public async Task DeactivateAsync()
    {
        if (!_initialised || _deactivated)
        {
            return;
        }

        _deactivated = true;
        await _plugin.DeactivateAsync(CancellationToken.None);
    }

    public string RootPath { get; }
    public InMemoryEventBus Bus { get; }
    public IAiExtensionRegistry Registry => _registry;
    private readonly IAiExtensionRegistry _registry;
    public TestPluginContext Context { get; }
    public TestLogger Logger => Context.TestLogger;
    public PluginBuilder Builder => _builder;

    public static AiTestHarness Create(bool initialise = true, IAiExtensionRegistry? registry = null)
    {
        var root = Path.Combine(Path.GetTempPath(), "aio-ml-intelligence-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return new AiTestHarness(root, initialise, registry);
    }

    public async Task<CapabilityResult> InvokeAsync(string capabilityId, object? arguments = null, CancellationToken cancellationToken = default)
    {
        var registration = _builder.Capabilities.FirstOrDefault(item => item.Descriptor.Id == capabilityId)
            ?? throw new InvalidOperationException($"Capability '{capabilityId}' is not registered by the plugin.");
        var element = arguments switch
        {
            null => AioJson.EmptyObject(),
            JsonElement json => json.Clone(),
            JsonNode node => JsonSerializer.SerializeToElement(node, AioJson.Options),
            _ => JsonSerializer.SerializeToElement(arguments, AioJson.Options)
        };
        var execution = new TestExecutionContext(Context.Project);
        var invocation = new CapabilityInvocation
        {
            ExecutionId = "exec_test_" + Interlocked.Increment(ref _executionCounter),
            CapabilityId = capabilityId,
            Arguments = element,
            Services = Context,
            Execution = execution
        };
        return await registration.Handler(invocation, cancellationToken);
    }

    public async Task<JsonNode> InvokeOkAsync(string capabilityId, object? arguments = null, CancellationToken cancellationToken = default)
    {
        var result = await InvokeAsync(capabilityId, arguments, cancellationToken);
        Assert.True(result.Success, $"Expected '{capabilityId}' to succeed but it failed: [{result.ErrorCode}] {result.Error}");
        Assert.NotNull(result.Output);
        return result.Output!;
    }

    public async Task<CapabilityResult> InvokeFailAsync(string capabilityId, object? arguments = null, string? expectedErrorCode = null)
    {
        var result = await InvokeAsync(capabilityId, arguments);
        Assert.False(result.Success, $"Expected '{capabilityId}' to fail but it succeeded.");
        if (expectedErrorCode is not null)
        {
            Assert.Equal(expectedErrorCode, result.ErrorCode);
        }

        return result;
    }

    public async Task<JsonNode> CreateProjectAsync(string path = ".", string name = "Test AI Project", string? objective = "Build a reliable baseline model.", string? disciplineId = null)
    {
        var args = new Dictionary<string, object?>
        {
            ["name"] = name,
            ["objective"] = objective,
            ["path"] = path
        };
        if (disciplineId is not null)
        {
            args["disciplineId"] = disciplineId;
        }

        return await InvokeOkAsync(CapabilityIds.ProjectCreate, args);
    }

    public async Task<JsonNode> CreateExperimentAsync(string projectPath = ".", string name = "Baseline experiment", object? extra = null)
    {
        var args = new Dictionary<string, object?>
        {
            ["projectPath"] = projectPath,
            ["name"] = name,
            ["objective"] = "Test whether a small model beats the baseline.",
            ["model"] = new
            {
                id = "model_baseline",
                name = "Baseline model",
                type = "classical-ml",
                architecture = "linear baseline",
                components = new[] { new { id = "features", name = "Feature encoder", kind = "input", description = "Encodes inputs." } }
            },
            ["hyperparameters"] = new Dictionary<string, object?> { ["learningRate"] = 0.01, ["epochs"] = 2 },
            ["seeds"] = new[] { 42 }
        };
        if (extra is not null)
        {
            foreach (var property in JsonSerializer.SerializeToElement(extra, AioJson.Options).EnumerateObject())
            {
                args[property.Name] = property.Value.Clone();
            }
        }

        return await InvokeOkAsync(CapabilityIds.ExperimentCreate, args);
    }

    public void Subscribe<TEvent>(Action<TEvent> handler)
        where TEvent : IAioEvent
    {
        _subscriptions.Add(Bus.Subscribe<TEvent>((evt, _) =>
        {
            handler(evt);
            return Task.CompletedTask;
        }));
    }

    public IReadOnlyList<IAioEvent> AllEvents()
    {
        lock (_eventsGate)
        {
            return _events.ToList();
        }
    }

    public IReadOnlyList<TEvent> Events<TEvent>()
        where TEvent : class, IAioEvent
    {
        lock (_eventsGate)
        {
            return _events.OfType<TEvent>().ToList();
        }
    }

    public IReadOnlyList<string> EventTypes()
    {
        lock (_eventsGate)
        {
            return _events.Select(evt => evt.EventType).ToList();
        }
    }

    public async Task<TEvent> WaitForEventAsync<TEvent>(Func<TEvent, bool> predicate, TimeSpan? timeout = null)
        where TEvent : class, IAioEvent
    {
        var limit = timeout ?? TimeSpan.FromSeconds(10);
        var deadline = DateTimeOffset.UtcNow + limit;
        while (DateTimeOffset.UtcNow < deadline)
        {
            lock (_eventsGate)
            {
                var match = _events.OfType<TEvent>().FirstOrDefault(predicate);
                if (match is not null)
                {
                    return match;
                }
            }

            await Task.Delay(20);
        }

        throw new TimeoutException($"Timed out waiting for event '{typeof(TEvent).Name}'. Observed: {string.Join(", ", EventTypes().Distinct())}");
    }

    public static async Task WaitUntilAsync(Func<Task<bool>> condition, string description, TimeSpan? timeout = null)
    {
        var limit = timeout ?? TimeSpan.FromSeconds(10);
        var deadline = DateTimeOffset.UtcNow + limit;
        while (DateTimeOffset.UtcNow < deadline)
        {
            if (await condition())
            {
                return;
            }

            await Task.Delay(20);
        }

        throw new TimeoutException($"Timed out waiting until {description}.");
    }

    private void SubscribeToAllSdkEvents()
    {
        var method = typeof(AiTestHarness).GetMethod(nameof(SubscribeReflected), BindingFlags.Instance | BindingFlags.NonPublic)!;
        foreach (var type in typeof(AiEvent).Assembly.GetTypes().Where(type => type.IsSubclassOf(typeof(AiEvent)) && !type.IsAbstract))
        {
            var subscription = (IDisposable)method.MakeGenericMethod(type).Invoke(this, null)!;
            _subscriptions.Add(subscription);
        }
    }

    private IDisposable SubscribeReflected<TEvent>()
        where TEvent : IAioEvent =>
        Bus.Subscribe<TEvent>((evt, _) =>
        {
            lock (_eventsGate)
            {
                _events.Add(evt);
            }

            return Task.CompletedTask;
        });

    public async ValueTask DisposeAsync()
    {
        try
        {
            await DeactivateAsync();
        }
        catch (Exception)
        {
            // Best-effort cleanup.
        }

        foreach (var subscription in _subscriptions)
        {
            subscription.Dispose();
        }

        try
        {
            if (Directory.Exists(RootPath))
            {
                Directory.Delete(RootPath, recursive: true);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
