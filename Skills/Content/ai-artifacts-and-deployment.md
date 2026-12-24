# Model Artifacts, Packaging and Deployment Guidance

Training produces more than a single weights file. This skill covers what to keep, how to trace it, and how to advise on packaging and deployment without overstepping what the container can actually do.

## Artifact types

Use the artifact `kind` values consistently (specialist plugins may add their own):

| Kind | What it is |
|---|---|
| `checkpoint` | Intermediate training state saved during training (often includes optimiser state; may be large). |
| `model-weights` | Saved learned parameters. |
| `final-model` | The chosen final trained model, possibly a bundle of weights plus config. |
| `tokenizer` | Tokeniser/vocabulary files for text models. |
| `model-configuration` | Architecture or runtime configuration needed to load the model. |
| `evaluation-report` | Metrics, plots, per-slice breakdowns or predictions produced by evaluation. |
| `exported-model` | A packaged/optimised model for inference (e.g. a portable inference format). |
| `training-log` | Logs/metrics exports from training. |
| `intermediate` / `other` | Anything else. |

## Managing artifacts

- Trainers report checkpoints through the job sink and results through `AiTrainingJobResult.Artifacts`; the container registers them with the experiment and job automatically (emitting `ai.artifact.registered`, and `ai.checkpoint.created` for checkpoints). Checkpoint files must exist inside the AI project root.
- Register anything else explicitly with `ai.artifact.register`, providing `kind`, project-relative `path`, optional `format`, `experimentId`, `jobId` and metadata. The file or directory must exist. Paths outside the project root and absolute paths are rejected.
- `ai.artifact.list` filters by experiment, job or kind. Use it before registering to avoid duplicates.
- Associate artifacts with their experiment and job so results are traceable. Do not assume a model is one weights file: bundles (directory of weights + configs + tokeniser), multiple shards and multiple formats are normal.
- Avoid registering large datasets or ephemeral caches as model artifacts; they belong to dataset records. Ignore large binary outputs in version control and store metadata plus a reproducible acquisition path.

## Choosing and exporting a model

- Select the final model from validated evidence (validation and evaluation results), not from the last checkpoint by default. Explain the choice and its metrics.
- Exporting/packaging is format-specific and depends on the project's framework (`frameworkId` selected from `ai.framework.list`) and its registered vendor/specialist plugins (e.g. converting PyTorch or TensorFlow models to ONNX, merging adapters, quantising). Load the skills of that framework integration first. Register exports with `ai.artifact.register` kind `exported-model`; specialists may emit `ai.model.exported`.
- Verify the exported artifact can be loaded and reproduces expected predictions on a sample before claiming it is ready.

## Debugging and triage

1. Identify the artifact (`ai.artifact.list`) → `experimentId`, `trainingJobId`.
2. Inspect the experiment (`ai.experiment.get`) for model definition, datasets, seeds, hardware, evaluations and failure.
3. Inspect the job snapshot (`ai.training.status`) and telemetry (`ai.training.telemetry`) for training anomalies.
4. Check `sizeBytes`, `format`, `isDirectory` and `providerId` to confirm the artifact is what you expect.
5. If something is missing (e.g. tokeniser or config), state it explicitly and register or regenerate it before deployment.

## Deployment guidance (not provisioning)

The root container does **not** provision infrastructure. It defines future-facing contracts (`IAiDeploymentProvider`) and offers `ai.deployment.guidance` to compare requirements with discovered hardware and list registered deployment providers.

Use it to advise the user:

- **Local inference:** simplest for development, demos and low-traffic or privacy-sensitive use when model and throughput fit local hardware. Consider CPU/GPU memory, startup time and concurrency.
- **Self-hosted inference server:** for controlled serving on your own machines or Kubernetes; requires containerisation, resource limits, monitoring, autoscaling and operations effort.
- **Managed ML platforms / cloud inference endpoints** (e.g. AWS, Azure, Google Cloud managed ML services): reduce operational burden and can scale or offer managed GPUs, at the cost of provider lock-in, data egress and per-use pricing. You cannot quote prices without checking; describe cost drivers and ask the user to verify current provider pricing.
- **Dedicated GPU instances / clusters and distributed training:** appropriate when local accelerator memory or count is insufficient, runs are long, or many experiments must run in parallel. Distributed training adds communication and engineering complexity; recommend only when a single device cannot realistically fit the model or the time budget.

Ground every recommendation in the actual experiment: model size, input length/resolution, latency/throughput target, traffic, privacy constraints and the requirements the user can quantify. Explain when local infrastructure is sufficient — do not push cloud services as a default. When suggesting external infrastructure, state what is limiting locally and which class of target fits; mention that a deployment integration sub-plugin is required to actually execute it.

## Honest reporting

If a deployment capability is unavailable, say "not supported yet / no deployment provider is registered" rather than implying the model is deployed. Distinguish guidance from action, and registered providers from unimplemented abstractions.
