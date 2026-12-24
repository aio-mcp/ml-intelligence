# AI Project Architecture and Lifecycle

Use this skill when creating a project, choosing an architecture, or deciding what to do next.

## Start from the objective

Before any model choice, establish with the user:

- **Problem and users:** what decision or output the system supports, and who consumes it.
- **Inputs and outputs:** what data is available at prediction time, in what form, and what the output must be.
- **Success criteria:** which metric(s) on which data, and what threshold matters. "It works well" is not a criterion.
- **Constraints:** latency, cost, privacy, licensing, explainability, hardware, maintenance capacity.
- **Failure cost:** what happens when the model is wrong, and whether errors are asymmetric.

Record this in the project (`ai.project.create`, then `ai.project.update`) and explain it back to the user for confirmation.

## Choose a framework with the user

Frameworks (PyTorch, TensorFlow, ONNX Runtime, classical ML libraries, vendor or in-house runtimes) are not hardcoded in the root container. Integration plugins register them through the SDK, and `ai.framework.list` returns the registered frameworks with their discipline compatibility, accelerator backends, language bindings, training/inference support, related skills and capabilities.

- Call `ai.framework.list` (optionally filtered by `disciplineId`, `requiresTraining`, `requiresInference` or `acceleratorBackend`) before choosing an architecture or creating a framework-specific project.
- **Ask the user which framework they want to use** and explain the trade-offs in plain language: fit with their discipline and hardware, training vs inference focus, team familiarity, ecosystem and deployment format. Do not select a framework silently on the user's behalf.
- If the list is empty, tell the user that no framework integration is installed and that the project can continue framework-agnostic; do not pretend PyTorch/TensorFlow/ONNX is available.
- Record the choice with `frameworkId` in `ai.project.create` or `ai.project.update`. Experiments inherit the project's framework unless overridden with their own `frameworkId`, and training job definitions carry the effective framework id so framework-specific executors and templates can act on it.
- A framework may be restricted to certain disciplines. An unknown id fails with `framework_not_found`; an incompatible one with `framework_not_compatible`. Both errors list the available options.
- Keep the project framework-agnostic (`frameworkId` omitted) when the user has no preference yet or the work is exploratory. Confirm the choice before installing framework-specific dependencies or scaffolding.

## Choose architecture deliberately

1. Start with the simplest baseline that could plausibly meet the objective (heuristic, linear/tree model, or small model). It validates the data and evaluation pipeline cheaply.
2. Identify the data type (tabular, text, image, audio, time series, graph, ...) and use `ai.discipline.list` to find the specialist sub-plugin whose skills cover architecture choice for that data.
3. Compare one or two realistic candidates, not a shopping list. Explain for each: what it is, why it fits the data and constraints, what it costs to train and run, and its main risks.
4. When settling on an architecture, describe **components** and **data flow** in the experiment's model definition (`ai.experiment.create`): what each component does, how tensors/data move through them, what training changes and what is frozen.
5. Never make a significant architecture decision silently. Present options with trade-offs and a recommendation, then wait for the user if the choice materially changes cost or outcome.

## Lifecycle stages

The container's default lifecycle is: `project-creation`, `configuration`, `environment-preparation`, `dataset-acquisition`, `dataset-preparation`, `architecture-definition`, `implementation`, `experimentation`, `training`, `evaluation`, `optimisation`, `export`, `deployment`.

- Stages are checkpoints, not mandatory gates. A small experiment may skip deployment; a research project may skip export.
- Use `ai.project.update` with `completeStageId` to mark progress and `currentStageId` / `reopenStageId` to move back when needed.
- Specialist templates and project providers may add custom stages (for example `llm-pretraining`); inspect them with `ai.project.get` or `ai.extension.list`.
- Do not mark a stage complete because it was mentioned. Mark it complete when its outcome exists and has been verified.

## Project structure

`ai.project.create` scaffolds:

```text
my-ai-project/
├── .aio-ai/            # container metadata: project.json, experiments/, runs/, artifacts/, datasets/, checkpoints/, telemetry/
├── src/
├── tests/
├── configuration/
└── README.md
```

- `.aio-ai/` is managed through capabilities; do not hand-edit running job files.
- Keep configuration versioned in `configuration/` and mirrored into experiment definitions.
- Templates must be framework-agnostic in the root container; specialist templates add framework files.
- Existing files are never overwritten by the default template; review `skippedFiles` and warnings.

## Delegation and customisation

- Specialist sub-plugins contribute `IAiDiscipline`, `IAiProjectTemplate` and `IAiProjectProvider` implementations. Check `ai.extension.list(kind='project-template')` for template parameters before calling `ai.project.create`.
- Project providers can validate a project and supply discipline-specific default configuration; creation fails with a clear `validation_failed` error if a provider rejects the project.
- If the user needs an architecture or framework convention that no installed template or skill covers, say so and either keep to general foundations or explain which sub-plugin capability is needed.

## Explaining the plan

After scaffolding, summarise: the objective, the lifecycle stages that apply, the first concrete next step, the specialist knowledge you will load, and the open decisions. Keep it proportional to the user's apparent expertise, and invite correction.
