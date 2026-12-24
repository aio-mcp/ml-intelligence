# AIO ML Intelligence — AI Container Plugin

The root AI container plugin for [AIO MCP](https://aio-mcp.github.io/core/). It provides the shared AI development SDK, AI project lifecycle, experiment history, background training job orchestration, observability on the core event bus, hardware discovery, external resource search with pagination, dataset provenance, model artifact management, deployment guidance, framework registration and general AI engineering skills.

The root container is deliberately small and framework-agnostic. It does not train models, implement LLM/vision/audio methods, download datasets, call vendor APIs or provision cloud infrastructure. Those capabilities belong in independently developed sub-plugins that reference the shared SDK. The goal is to help an LLM guide a user through building genuinely sound AI systems — from objective and architecture through experimentation, training, evaluation and a clear path to deployment — while explaining decisions honestly.

## Repository layout

```text
ml-intelligence/
├── AioMcp.Plugins.MlIntelligence.csproj     # root AI container plugin (plugin id aio.ml-intelligence)
├── aio.plugin.json                          # plugin manifest
├── MlIntelligencePlugin.cs                  # IAioPlugin + lifecycle entry point
├── Capabilities/                            # 27 container capabilities
├── Runtime/                                 # stores, event publisher, job manager, hardware, foundations
├── Skills/Content/*.md                      # embedded general AI skills
├── sdk/AioMcp.MlIntelligence.Sdk/           # shared framework-agnostic contracts (assembly *.Sdk)
├── tests/AioMcp.Plugins.MlIntelligence.Tests/  # xunit tests
├── MlIntelligence.slnx
└── .github/workflows/ci.yml
```

## Boundary of responsibility

| Responsibility | Owner |
|---|---|
| Shared AI SDK (contracts, events, extension registry, framework metadata) | Root AI plugin (`AioMcp.MlIntelligence.Sdk`) |
| AI project lifecycle and scaffolding coordination | Root AI plugin |
| General AI knowledge and guided-development skills | Root AI plugin |
| Experiment history, background training job contracts and orchestration | Root AI plugin |
| Event bus integration, lifecycle/telemetry observability, telemetry persistence | Root AI plugin |
| Hardware discovery baseline, resource assessment and external search contracts | Root AI plugin |
| Framework registration and selection flow | Root AI plugin (SDK) + vendor/integration sub-plugins (registrations) |
| LLM, vision, audio model architecture, training, tokenisation and evaluation depth | Specialist sub-plugins |
| PyTorch / TensorFlow / ONNX / vendor framework implementations | Vendor or framework integration sub-plugins |
| External API integrations (Hugging Face, repositories, catalogues) | Integration sub-plugins |
| Dataset/model downloads and format conversion | Integration sub-plugins (not the root) |
| Cloud provisioning and distributed training | Future deployment/training integrations (contracts only in the root) |

## Shared SDK: `AioMcp.MlIntelligence.Sdk`

The SDK lives in `sdk/AioMcp.MlIntelligence.Sdk`, targets `net10.0`, depends only on `AIO.Sdk`, and has XML documentation for its public contracts. Its assembly name ends with `.Sdk` so the AIO MCP host unifies it across plugin load contexts: events and contracts published by one sub-plugin have the same type identity in another. Sub-plugins reference the package/project, never copy the types.

### Core models

- **Projects and lifecycle:** `AiProject`, `AiProjectStageDefinition`, `AiProjectStages` (13 default stages), `AiProjectStatuses`, custom stages.
- **Resources and datasets:** `AiResourceReference` (provider, resource type, external id, version, location, access requirements, metadata), `AiDatasetRecord`, `AiDatasetReference`, statuses and roles.
- **Models and experiments:** `AiModelDefinition` (architecture, components, data flow, estimated parameters), `AiExperimentRecord` (framework, model, datasets, hyperparameters, configuration, seeds, status, jobs, evaluations, benchmarks, artifacts, failure, hardware, duration, warnings).
- **Training jobs:** `AiTrainingJobDefinition`, `AiJobStates`, `AiJobProgress`, `AiTrainingTelemetry` (losses, learning rate, batch size, throughput, duration, ETA, resource usage, extra metrics), `AiCheckpointInfo`, `AiTrainingJobResult`, `AiTrainingJobSnapshot`.
- **Artifacts:** `AiModelArtifact`, `AiModelArtifactRegistration`, `AiArtifactKinds` (checkpoint, weights, final model, tokenizer, configuration, evaluation report, exported model, training log, intermediate, other).
- **Failures:** `AiFailure` (stage, category, message, error code, associations, diagnostics, suggested actions, retryable), `AiFailureCategories`, `AiErrorCodes`, `AiDiagnostic`.
- **Hardware:** `AiResourceSnapshot`, CPU/memory/storage/GPU records, `AiResourceRequirements`, `AiResourceCapabilities`.
- **Search and pagination:** `AiSearchRequest`, `AiSearchResponse`, `AiSearchResult`, `AiPaginationInfo` (`HasMore`, `NextCursor`, `PageSize`, `TotalCount`, `ProviderContinuation`), `AiResourceDetails`, `AiProviderException`.
- **Evaluation and benchmarking:** `AiEvaluationRequest/Result`, `AiBenchmarkRequest/Result`.
- **Deployment (future-facing):** `AiDeploymentTarget`, `AiModelPackage`, `AiInferenceEnvironment`, `AiDeploymentConfiguration`, `AiDeploymentGuidance`, `AiDeployment`, `AiDeploymentStatus`, `AiRuntimeTelemetry`, `AiDeploymentStates`.

### Contracts

`IAiDiscipline`, `IAiFramework`, `IAiProjectProvider`, `IAiProjectTemplate`, `IAiTrainingJobExecutor` + `IAiTrainingJobRun` + `IAiTrainingJobSink`, `IAiEvaluationProvider`, `IAiBenchmarkProvider`, `IAiResourceProvider`, `IAiModelArtifactProvider`, `IAiExternalApiProvider`, `IAiDeploymentProvider`, `IAiObservabilityProvider`. Contracts are small interfaces using composition; there is no inheritance hierarchy.

### Extension registry

`AiContainerExtensions.Shared` is the process-wide `IAiExtensionRegistry`. Because the SDK assembly is shared in the default load context, a sub-plugin can register from `Configure` or `InitializeAsync` and the root container sees it regardless of load order. Registrations are typed:

```csharp
var registry = AiContainerExtensions.Shared;
using var discipline = registry.Register(new MyDiscipline(), context.PluginId);
using var framework  = registry.Register(new MyFramework(), context.PluginId);   // IAiFramework
using var template   = registry.Register(new MyTemplate(), context.PluginId);
using var executor   = registry.Register(new MyTrainingExecutor(), context.PluginId);
using var search     = registry.Register(new MyExternalApiProvider(), context.PluginId);
```

Duplicate ids within a contract throw. Dispose tokens in `DeactivateAsync` or call `UnregisterAll(pluginId)`. `IAiExtensionRegistry` can be instantiated for isolated tests.

### AI frameworks (vendor registration)

Frameworks are not hardcoded. Vendor and integration plugins register `IAiFramework` implementations describing their runtime (for example PyTorch, TensorFlow, ONNX Runtime or an in-house engine) with:

- `Id`, `Name`, `Description`, `Version`;
- `Disciplines` it supports (`*` for all);
- `Categories` (training, inference, deep learning, ...);
- `LanguageBindings`, `SupportedAcceleratorBackends` (`cpu`, `cuda`, `rocm`, `metal`, vendor backends);
- `SupportsTraining`, `SupportsInference`;
- specialist `Skills` and `Capabilities`.

The root capability `ai.framework.list` lists registered frameworks (filterable by discipline, training/inference needs and accelerator backend) and instructs the model to **ask the user which framework to use** before creating a project or architecture. The choice is recorded as `frameworkId` on `ai.project.create`, can be changed with `ai.project.update`, is inherited by experiments (overridable via `ai.experiment.create frameworkId`), and is passed to project templates (`AiProjectTemplateRequest.FrameworkId`), experiment events and training job definitions (`AiTrainingJobDefinition.FrameworkId`) so framework-specific templates and executors can act on it. Unknown frameworks return `framework_not_found`; incompatible frameworks return `framework_not_compatible`. A project may remain framework-agnostic (`frameworkId` omitted) when the user has no preference or no framework plugin is installed.

### Domain events on the core AIO MCP event bus

All events derive from `AioEvent` (via `AiEvent`, which adds `ProjectId`, `ExperimentId`, `TrainingJobId`), have stable `ai.*` event types from `AiEventTypes`, and are published through `IPluginContext.Events` on the existing host event bus. No separate bus is introduced.

| Group | Event types |
|---|---|
| Project lifecycle | `ai.project.created`, `ai.project.updated`, `ai.project.stage.changed`, `ai.environment.prepared` |
| Dataset lifecycle | `ai.dataset.discovered`, `ai.dataset.acquired`, `ai.dataset.preprocessing.started`, `ai.dataset.preprocessing.completed` |
| Model and experiment | `ai.model.initialised`, `ai.experiment.created` |
| Training | `ai.training.started`, `ai.training.progress`, `ai.training.telemetry`, `ai.checkpoint.created`, `ai.training.paused`, `ai.training.resumed`, `ai.training.completed`, `ai.training.failed` |
| Evaluation and benchmarks | `ai.evaluation.started`, `ai.evaluation.completed`, `ai.evaluation.failed`, `ai.benchmark.started`, `ai.benchmark.completed`, `ai.benchmark.failed` |
| Artifacts and deployment | `ai.artifact.registered`, `ai.model.exported`, `ai.deployment.initiated` |
| Background jobs | `ai.job.submitted`, `ai.job.status.changed`, `ai.job.completed`, `ai.job.failed`, `ai.job.cancelled` |
| Capability execution | `ai.capability.executed` (every root capability invocation, success or structured failure) |

Every project-scoped event is also appended as a JSON line to `<ai-project>/.aio-ai/telemetry/events.jsonl`. Registered `IAiObservabilityProvider` implementations receive every published event. Subscriber and observer failures are logged and never break the originating operation; event publication semantics (ordering, no replay, no transactions) are those of the core bus.

## Root plugin capabilities (`aio.ml-intelligence`)

27 capabilities, all prefixed `ai.`:

| Capability | Purpose |
|---|---|
| `ai.project.create` | Scaffold a project with `.aio-ai/`, `src/`, `tests/`, `configuration/`, README and template files from a registered template; validates discipline, framework and project providers; records objective, tags, custom stages and configuration; emits `ai.project.created`. |
| `ai.project.get` | Project definition, lifecycle stages/progress, counts and ids of datasets, experiments, jobs and artifacts. |
| `ai.project.update` | Update metadata, status, tags, discipline, framework, configuration/metadata merge, add custom stages, set/complete/reopen stages; emits `ai.project.updated` and `ai.project.stage.changed`. |
| `ai.project.list` | Discover AI projects under the current project root (bounded depth) with status/discipline filters. |
| `ai.discipline.list` | Built-in `foundations` discipline plus specialist disciplines; routes to their categories, skills, capabilities, templates and compatible frameworks. |
| `ai.framework.list` | Registered AI frameworks/runtimes with owner plugin, disciplines, accelerator backends, language bindings, training/inference support and linked skills/capabilities; guides the model to ask the user which framework to use. |
| `ai.extension.list` | Lists all registered extensions by kind (discipline, framework, project-provider, project-template, training-executor, evaluation-provider, benchmark-provider, resource-provider, model-artifact-provider, external-api-provider, deployment-provider, observability-provider) with built-in entries and details. |
| `ai.dataset.add` | Register an external dataset reference with provenance (provider, external id, version, location, access/licence, metadata), role, splits and status; emits discovered (+ acquired). |
| `ai.dataset.status.set` | Record acquired, preparing, prepared, failed or referenced; emits acquired / preprocessing started / completed events. |
| `ai.dataset.list` | List registered datasets with status/role filters. |
| `ai.artifact.register` | Register a file or directory artifact (checkpoint, final model, tokenizer, report, exported model, ...) linked to the project and optionally experiment/job; uses a specialist `IAiModelArtifactProvider` for its declared kinds or the built-in local provider; emits `ai.artifact.registered`. |
| `ai.artifact.list` | List artifacts filtered by experiment, job or kind. |
| `ai.experiment.create` | Record experiment objective, declarative model definition (components, data flow, input/output, configuration), datasets, framework, hyperparameters, configuration, seeds and tags; captures local hardware; emits `ai.model.initialised` and `ai.experiment.created`. |
| `ai.experiment.get` | Experiment with its job snapshots and artifacts. |
| `ai.experiment.list` | Experiment summaries with status/tag filters. |
| `ai.experiment.compare` | Side-by-side configuration, model, datasets, seeds, hardware summary, duration, hyperparameters, evaluation metrics, benchmark scores, artifact ids and failures. |
| `ai.training.submit` | Resolve executor, validate synchronously, persist and submit a background training job; returns immediately with `jobId`, validation warnings and guidance. |
| `ai.training.status` | Job state, progress, latest telemetry, warnings, structured failure, result, artifact ids, pause/resume support. Detects jobs orphaned by a host stop and reports them as `interrupted`. |
| `ai.training.telemetry` | Telemetry history in order with `limit` and `after` filters. |
| `ai.training.control` | `pause`, `resume` or `cancel`; pause/resume only when the executor reports support. |
| `ai.training.list` | Job summaries filtered by experiment/state. |
| `ai.evaluation.run` | Run a registered `IAiEvaluationProvider`, record the result/failure in experiment history and emit started/completed/failed events. |
| `ai.benchmark.run` | Run a registered `IAiBenchmarkProvider`, record scores/failure and emit benchmark events. |
| `ai.hardware.discover` | Aggregate built-in local hardware (CPU, memory, storage) with registered `IAiResourceProvider`s; isolates provider failures/timeouts. |
| `ai.deployment.guidance` | Compare concrete requirements with discovered hardware; report satisfied/unsatisfied/unknown checks, `localSufficient`, limiting factors, unknowns, practical recommendations, registered deployment providers and honest notes. No provisioning. |
| `ai.resource.search` | Search an `IAiExternalApiProvider` with normalized query/filter/sort/page size/cursor/provider continuation; echoes pagination so every page can be retrieved; provider errors keep stable codes. |
| `ai.resource.inspect` | Inspect one external resource's metadata, tags, access requirements and details. |

### AI project structure

`ai.project.create` (default `foundations` template) creates:

```text
my-ai-project/
├── .aio-ai/
│   ├── project.json          # AiProject definition and lifecycle state
│   ├── experiments/{id}.json # experiment history
│   ├── runs/{jobId}/         # job.json snapshot + telemetry.jsonl
│   ├── artifacts/index.json  # artifact registry
│   ├── datasets/index.json   # dataset provenance
│   ├── checkpoints/          # training checkpoints
│   ├── telemetry/events.jsonl# project-scoped events
│   └── README.md
├── src/
├── tests/
├── configuration/            # README + training.example.json
└── README.md
```

Existing files are never overwritten by the default template (`skippedFiles` + warnings are returned). All relative paths are validated to stay inside the project root; filesystem errors are structured, not raw exceptions.

### Lifecycle

Default stages: `project-creation`, `configuration`, `environment-preparation`, `dataset-acquisition`, `dataset-preparation`, `architecture-definition`, `implementation`, `experimentation`, `training`, `evaluation`, `optimisation`, `export`, `deployment`. Stages are checkpoints, not gates. Templates and `ai.project.update` can add custom stages; specialist plugins can also construct `AiEnvironmentPreparedEvent`, `AiModelExportedEvent` and `AiDeploymentInitiatedEvent` on the shared bus.

### Background training jobs

Training never blocks the conversation:

1. `ai.training.submit` resolves the executor (explicit `executorId` or the only registered executor matching the discipline), merges hyperparameters/configuration over the experiment, and passes `FrameworkId`.
2. The executor's `Validate` runs synchronously. Errors fail with `validation_failed` (no job is persisted); warnings are returned for the model to explain.
3. The job is persisted to `.aio-ai/runs/{jobId}/job.json`, linked to the experiment, and started on the thread pool. The capability returns a `jobId` immediately.
4. The job runs with its own `CancellationTokenSource` linked only to container shutdown — never to the MCP request or chat cancellation. Closing the request or continuing the conversation does not affect it.
5. Executors report progress, telemetry, checkpoints and warnings through `IAiTrainingJobSink`; each report is persisted and published (`ai.training.progress`, `ai.training.telemetry`, `ai.checkpoint.created`), and checkpoints/result artifacts are registered and linked to the experiment.
6. Completion, failure or cancellation is recorded asynchronously with structured `AiFailure` data and events (`ai.job.status.changed`, `ai.training.completed`/`failed`, `ai.job.completed`/`failed`/`cancelled`).
7. Pause/resume are optional per run (`supportsPause`/`supportsResume`); unsupported operations return `pause_not_supported` / `resume_not_supported` instead of assuming support. Cancel changes state to `cancelling`, signals the token and run, and finalizes to `cancelled`.
8. If the host stops while a job is active, the persisted job is reported as `interrupted` with a `host-restart` failure and suggested next steps — never left claiming to be running. Persisted telemetry is still loaded.

The root container ships no training executor. Install a specialist sub-plugin to submit jobs; without one, `ai.training.submit` fails with `executor_not_found` listing registered executors.

### Hardware, resources and deployment guidance

The built-in local provider reports CPU architecture/cores, approximate memory and storage, and lists only the `cpu` acceleration backend. It intentionally does not probe GPUs: GPU inventory requires a registered `IAiResourceProvider` declaring `gpu-inventory`. Unknown data is reported as unknown, CPU-only development is treated as valid, and provider failures/timeouts (15 s) become structured error entries. `ai.deployment.guidance` compares requirements against discovered data and explains when local hardware is sufficient, which resource limits the workload, and when external infrastructure is appropriate — without quoting invented prices/times and without provisioning anything.

### External resource search

The root defines search contracts and capability orchestration but no vendor integration. `ai.resource.search` accepts `provider`, `query`, `resourceType`, `filters`, `sortBy`, `sortDirection`, `pageSize` (1–200), `cursor` and `continuation`, and returns `results`, `count`, `pagination` (`hasMore`, `nextCursor`, `pageSize`, `totalCount`, `providerContinuation`), `metadata`, `warnings` and next-page guidance. `hasMore` is true when the provider says so or a cursor exists; a provider claiming more results without any continuation token produces a warning. Providers may use cursors, provider-specific continuation values or both. `ai.resource.inspect` retrieves detail.

## General AI skills

Embedded Markdown skills registered by the root plugin (load only what the current stage needs):

| Skill | Focus |
|---|---|
| `ai-development-fundamentals` | Entry routing; ML vocabulary, learning paradigms, data splits, loss/metrics, overfitting, cost honesty, stack discovery (disciplines, frameworks, providers). |
| `ai-project-architecture` | Objectives, baseline first, architecture options and explanation, lifecycle usage, framework choice with the user, structure, delegation. |
| `ai-guided-development` | Explaining framework/architecture choices, components, data flow, training changes, datasets, metrics, hardware limits at the user's level; avoiding silent decisions. |
| `ai-dataset-quality` | Provenance, licensing, representativeness, labels, leakage, duplicates, splits, preprocessing, dataset capabilities and paginated search. |
| `ai-experiment-design` | Hypothesis, baselines, one factor at a time, decision rules, recording and comparing experiments. |
| `ai-training-fundamentals` | Loss, optimisers, LR, batch size, precision, telemetry interpretation, background jobs, pause/resume/cancel, failure handling, cost honesty. |
| `ai-evaluation-fundamentals` | Metrics by task, protocol, uncertainty, baselines, evaluation/benchmark providers, interpreting results and benchmark cautions. |
| `ai-hardware-and-resources` | CPU/GPU/memory/storage/backends, bottlenecks, local vs external, honest scaling and cost trade-offs. |
| `ai-experiment-reproducibility` | Seeds, versioned configs, dataset revisions, environment/framework versions, history and failure records, reconstruction workflow. |
| `ai-artifacts-and-deployment` | Artifact kinds and provenance, checkpoint vs final model, export/packaging, deployment targets and trade-offs, guidance vs action. |

Specialist knowledge (LLM, vision, audio, PyTorch, TensorFlow, ONNX, Hugging Face, ...) belongs in sub-plugin skills and is discovered through `ai.discipline.list`, `ai.framework.list` and `ai.extension.list` rather than being hardcoded in the root.

## Build, test and install

Requirements: .NET 10 SDK; AIO MCP CLI/runtime (AIO.Sdk 0.0.9).

```bash
dotnet restore MlIntelligence.slnx
dotnet build MlIntelligence.slnx -c Release
dotnet test MlIntelligence.slnx -c Release
dotnet pack AioMcp.Plugins.MlIntelligence.csproj -c Release -o artifacts/packages   # packs plugin + SDK project reference dependency
```

Install into AIO MCP:

```bash
aio-mcp install ./bin/Release/net10.0 --grant --trust
```

Local development without installing (run inside the repository; `--dev` discovers `bin/*/net10.0`):

```bash
aio-mcp --dev list-actions --tag ai
aio-mcp --dev call-capability ai.framework.list '{}'
aio-mcp --dev call-capability ai.project.create '{"name":"Demo","objective":"Explain a baseline model.","path":"demo-project"}'
```

For isolated test homes use `--home /tmp/aio-ml-home` (or any empty directory). The root plugin manifest declares only `FileSystemRead` and `FileSystemWrite`; network access and process execution belong to integration plugins that need them.

## What is intentionally not implemented

- No LLM, vision or audio architecture/training implementations; no transformer, tokeniser or model code.
- No PyTorch, TensorFlow, ONNX or other ML framework dependency or implementation.
- No Hugging Face or other vendor API integration, no dataset/model downloads.
- No training executor, evaluation provider, benchmark provider, resource/accelerator provider, external API provider, artifact provider or deployment provider is bundled. Tests register fakes through the SDK to verify the contracts and orchestration.
- No cloud provisioning, distributed training implementation or experimentation UI.

## Verification

`dotnet test` (27 tests) covers plugin/manifest registration, SDK extension registry, vendor framework registration and selection, project lifecycle and custom stages, specialist discipline/provider/template/observer registration, a simulated separately developed sub-plugin contributing capabilities/skills/discipline/framework/trainer, dataset provenance events, experiments and comparison, artifacts and artifact providers, background job submission/cancellation independence, telemetry/checkpoints/artifacts, validation and structured failures, pause/resume/cancel support flags, persisted interrupted jobs, hardware discovery isolation, deployment guidance, paginated external search (cursor and provider continuation) and event-bus resilience. See `.github/workflows/ci.yml` for the build/test/pack pipeline.
