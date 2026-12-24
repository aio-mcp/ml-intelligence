# Reproducibility, Provenance and History

A result that cannot be reproduced or explained is of limited engineering value. Build reproducibility in from the first experiment rather than reconstructing it afterwards.

## What makes a run reproducible

1. **Random seeds:** set seeds for every source of randomness (Python/NumPy/ML framework, data shuffling, augmentation, dropout, sampler). Record seeds in the experiment (`ai.experiment.create` `seeds`) and job. Remember that some GPU operations are nondeterministic even with seeds; note when bit-exact reproduction is not guaranteed.
2. **Versioned configuration:** every meaningful run must be describable by a configuration file or recorded experiment fields. Never rely on edited defaults or ad-hoc notebook state. Keep configuration in `configuration/` and mirror effective hyperparameters/configuration into the experiment. When changing something, record what changed and why.
3. **Dataset provenance and revision:** record provider, external id, revision/tag and local path (`ai.dataset.add`, `ai.dataset.status.set`). If preprocessing changes the data, record the preprocessing configuration and summary so a prepared dataset can be regenerated. Checksums or immutable snapshots are ideal for critical work.
4. **Code and model versioning:** keep code in version control and reference the commit for each experiment (in notes/metadata or tags). Record the model definition (architecture, components, configuration) in the experiment.
5. **Environment:** record the runtime, framework (the experiment's `frameworkId`, such as PyTorch, TensorFlow, ONNX or a vendor runtime), framework version, dependencies and hardware context. Container images or pinned dependency files make environments reproducible. Experiment records capture a hardware snapshot automatically; framework versions and package locks belong in configuration and notes.
6. **Execution history:** training jobs persist definitions, state, telemetry, warnings, failures, and results under `.aio-ai/runs/{jobId}/`. Evaluation and benchmark results are stored in the experiment. Artifacts record the experiment and job that produced them.

## Using the container to keep history

- `ai.experiment.create` captures model, datasets, hyperparameters, configuration, seeds and hardware.
- `ai.training.submit` creates a job linked to the experiment with effective merged hyperparameters/configuration and seeds. Checkpoint artifacts reported by trainers are registered with the job and experiment; final result artifacts are registered on completion.
- `ai.experiment.get` returns the experiment, its job snapshots and artifacts.
- `ai.experiment.compare` puts configuration, seeds, hardware, duration, metrics and failures side by side.
- `ai.training.telemetry` retrieves historical samples; `ai.training.list` finds earlier jobs.
- `ai.artifact.register` and `ai.artifact.list` capture artifacts beyond those a trainer reports automatically (e.g. exported models, reports, tokenisers).

## Reconstructing what happened

To answer "why did this model behave like this?" or "what produced this artifact?":

1. Load the artifact record (`ai.artifact.list`) → `experimentId` and `trainingJobId`.
2. Load the experiment (`ai.experiment.get`) → model definition, datasets, hyperparameters, seeds, hardware, evaluations and failure.
3. Load the job snapshot and telemetry → state, warnings, progress, telemetry trends and failure.
4. Check that everything needed is present; if not, state which information is missing rather than inventing it. Propose adding it to the next run (for example register the missing artifact or record a seed).

## Failures as data

Failures are recorded as structured `AiFailure` records (stage, category, message, errorCode, diagnostics, suggested actions, retryable) on jobs, experiments and evaluations. Preserve them. When retrying, explain what changed and create a new job/experiment record rather than overwriting the failed one.

## Honest limits

- Reproducibility is not binary. Distinguish "same configuration, statistically consistent result" from "bit-exact identical weights".
- Nondeterministic hardware operations, floating-point reduction order, nondeterministic data pipelines, external services and mutable datasets can all break exact reproduction. Identify which applies and explain it.
- If a dataset was acquired from a mutable remote source without a pinned revision, flag the reproducibility risk.
