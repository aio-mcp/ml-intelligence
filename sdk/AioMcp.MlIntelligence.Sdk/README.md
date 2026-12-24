# AioMcp.MlIntelligence.Sdk

Framework-agnostic shared contracts for the AIO MCP AI container (`aio.ml-intelligence`).

Specialist sub-plugins and framework vendors reference this package to contribute AI disciplines, frameworks (PyTorch, TensorFlow, ONNX Runtime, proprietary runtimes, ...), projects, templates, training executors, evaluation and benchmark providers, hardware/resource providers, external resource search providers, artifact providers, deployment integrations and observability providers. The SDK depends only on `AIO.Sdk`; it has no dependency on any machine-learning framework.

## Namespaces

| Namespace | Contents |
|---|---|
| `AioMcp.MlIntelligence.Sdk` | SDK version and identity constants. |
| `AioMcp.MlIntelligence.Sdk.Models` | Project, lifecycle, dataset, model, experiment, training job, telemetry, artifact, failure, hardware, search/pagination, evaluation, benchmark and deployment records. |
| `AioMcp.MlIntelligence.Sdk.Abstractions` | Provider and executor contracts: `IAiDiscipline`, `IAiFramework`, `IAiProjectProvider`, `IAiProjectTemplate`, `IAiTrainingJobExecutor`, `IAiTrainingJobRun`, `IAiTrainingJobSink`, `IAiResourceProvider`, `IAiExternalApiProvider`, `IAiEvaluationProvider`, `IAiBenchmarkProvider`, `IAiModelArtifactProvider`, `IAiDeploymentProvider`, `IAiObservabilityProvider`. |
| `AioMcp.MlIntelligence.Sdk.Extensibility` | `IAiExtensionRegistry`, the shared `AiContainerExtensions.Shared` registry and `AiExtensionKinds`. |
| `AioMcp.MlIntelligence.Sdk.Eventing` | `AiEvent` base type, concrete `ai.*` events and `AiEventTypes` constants. Events are published on the core AIO MCP event bus (`IPluginContext.Events`). |

## Registering extensions

Register concrete implementations against their contract interfaces through `IAiExtensionRegistry` (normally `AiContainerExtensions.Shared`). Keep the returned tokens and dispose them in `DeactivateAsync`, or call `UnregisterAll(pluginId)`.

```csharp
using AIO.Sdk;
using AIO.Sdk.Categories;
using AioMcp.MlIntelligence.Sdk.Abstractions;
using AioMcp.MlIntelligence.Sdk.Extensibility;
using AioMcp.MlIntelligence.Sdk.Models;

public sealed class LlmDiscipline : IAiDiscipline
{
    public string Id => "llm";
    public string Name => "LLM Development";
    public string Description => "Transformer architecture, tokenisation, fine-tuning and LLM evaluation.";
    public string Version => "1.0.0";
    public IReadOnlyList<string> Categories => ["ai.llm"];
    public IReadOnlyList<string> Skills => ["llm-architecture", "llm-tokenisation"];
    public IReadOnlyList<string> Capabilities => ["llm.train"];
    public IReadOnlyList<string> Tags => ["llm", "transformer"];
}

/// A vendor plugin can register PyTorch, TensorFlow, ONNX Runtime or its own framework/runtime.
public sealed class PyTorchFramework : IAiFramework
{
    public string Id => "pytorch";
    public string Name => "PyTorch";
    public string Description => "Open-source deep learning framework for training and inference.";
    public string Version => "2.x";
    public IReadOnlyList<string> Disciplines => ["*"];                       // or e.g. ["llm", "vision"]
    public IReadOnlyList<string> Categories => ["deep-learning", "training"];
    public IReadOnlyList<string> LanguageBindings => ["python", "cpp"];
    public IReadOnlyList<string> SupportedAcceleratorBackends => ["cpu", "cuda", "rocm", "mps"];
    public bool SupportsTraining => true;
    public bool SupportsInference => true;
    public IReadOnlyList<string> Skills => ["pytorch-training"];
    public IReadOnlyList<string> Capabilities => ["llm.train"];
}

public sealed class LlmPlugin : IAioPlugin, IAioPluginLifecycle
{
    private readonly List<IDisposable> _registrations = [];

    public void Configure(IPluginBuilder builder)
    {
        builder
            .AddCategory(new TaskCategoryDescriptor { Id = "ai.llm", Name = "LLM Development" })
            .AddCapability<LlmTrainCapability>()
            .AddSkill(...);
    }

    public Task InitializeAsync(IPluginContext context, CancellationToken cancellationToken)
    {
        var registry = AiContainerExtensions.Shared;
        _registrations.Add(registry.Register(new LlmDiscipline(), context.PluginId));
        _registrations.Add(registry.Register(new PyTorchFramework(), context.PluginId));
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
```

| Contract | Purpose |
|---|---|
| `IAiDiscipline` | Declares an AI discipline and routes to its categories, skills and capabilities. |
| `IAiFramework` | Registers an AI framework/runtime (PyTorch, TensorFlow, ONNX, vendor runtime) with supported disciplines, accelerator backends, language bindings, training/inference support, skills and capabilities. The root plugin lists registered frameworks through `ai.framework.list` so the model can ask the user which one to use. |
| `IAiProjectProvider` | Validates discipline-specific project definitions and supplies default configuration. |
| `IAiProjectTemplate` | Plans directories, files, configuration and custom stages for project scaffolding (side-effect free). |
| `IAiTrainingJobExecutor` | Validates a job synchronously and starts it in the background, returning an `IAiTrainingJobRun`. |
| `IAiEvaluationProvider` / `IAiBenchmarkProvider` | Run evaluation or benchmarks and report metrics/scores and artifacts. |
| `IAiResourceProvider` | Discovers hardware or compute resources (accelerators, clusters, ...). |
| `IAiModelArtifactProvider` | Registers artifacts of specialist kinds (e.g. remote model stores or export formats). |
| `IAiExternalApiProvider` | Searches an external resource API and normalizes results and pagination. |
| `IAiDeploymentProvider` | Future-facing contract for deployment assessment, provisioning, status and teardown. The root plugin implements none. |
| `IAiObservabilityProvider` | Receives every event published by the root plugin (`ObserveAsync(IAioEvent, ct)`). |

The contract assembly name ends with `.Sdk`, so the AIO MCP host unifies it across plugin load contexts and event or contract types keep a single identity. A vendor sub-plugin that defines its own SDK should also name its contract assembly `*.Sdk`.

## Background training contract

Implement `IAiTrainingJobExecutor` to run training in the background:

- `Validate(context)` runs synchronously before submission and returns errors and warnings. The context includes the job definition (including `FrameworkId`), project, experiment and project root.
- `StartAsync(context, cancellationToken)` starts work and returns an `IAiTrainingJobRun` promptly. The token is cancelled on job cancellation or container shutdown, never by the chat request that submitted the job.
- The run reports progress, telemetry, checkpoints and warnings through `context.Sink` (`IAiTrainingJobSink`). Metrics are optional; use `AiTrainingTelemetry.Metrics` for trainer-specific values.
- `Completion` completes with `AiTrainingJobResult`; cancellation surfaces as `OperationCanceledException`. Report produced files in `Artifacts` and checkpoints through the sink using project-relative paths that exist under the project root.
- `SupportsPause` / `SupportsResume` advertise optional pause and resume support; the container never assumes them.
- `context.WorkingDirectory` is the job run directory (`.aio-ai/runs/{jobId}`).

## External search pagination

`IAiExternalApiProvider.SearchAsync` receives an `AiSearchRequest` (query, resource type, filters, sort, page size, opaque `Cursor`, and `ProviderContinuation`) and returns `AiSearchResponse` with normalized `AiPaginationInfo` (`HasMore`, `NextCursor`, `PageSize`, `TotalCount`, `ProviderContinuation`). Providers translate their native paging into these fields; the root capability echoes tokens so callers can retrieve every page. Throw `AiProviderException(message, errorCode, providerId, retryable, details)` for actionable failures.
