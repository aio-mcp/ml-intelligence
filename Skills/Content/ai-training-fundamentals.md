# Training Fundamentals and Background Jobs

Training adjusts a model's parameters to reduce a loss on training data. It is iterative, compute-intensive and often takes much longer than the rest of development. This skill covers the general concepts, how to run and supervise jobs in the container, and how to interpret what you see.

## Concepts

- **Loss function:** what the optimiser minimises. Mean squared error for regression, cross-entropy for classification, next-token cross-entropy for language models, and so on. The loss must encode the objective meaningfully.
- **Gradient and optimiser:** gradients indicate how to change each parameter to reduce loss. Optimisers (SGD with momentum, Adam, AdamW) decide how to turn gradients into updates and keep internal state (e.g. moving averages).
- **Learning rate:** step size for updates. Too high causes divergence or oscillation; too low causes very slow or stuck training. Learning-rate schedules (warmup, cosine/linear decay) often help and should be recorded.
- **Batch size:** examples per update. Larger batches give less noisy gradients and better hardware utilisation but need more memory and may need learning-rate adjustment. Memory is usually dominated by activations, which grow with batch size, sequence length and model width/depth.
- **Epochs and steps:** one epoch is one pass over the training set; a step is one optimiser update. Long training is many steps.
- **Regularisation:** weight decay, dropout, data augmentation, early stopping. It trades training fit for generalisation.
- **Precision:** float32, float16, bfloat16 and quantisation trade numerical range/precision for memory and speed. Numerical issues (NaNs, loss spikes) often relate to precision, learning rate or bad data.
- **Gradient accumulation / checkpointing:** techniques to fit larger effective batches or larger models in limited memory, at the cost of speed or recomputation.

## Reading telemetry

Training executors report telemetry through the container sink. Every metric is optional; use what is reported.

| Signal | What to look for |
|---|---|
| Training loss | Should trend down and stabilise. Rising or NaN/Inf indicates instability (learning rate, precision, bad data). |
| Validation loss | Should fall then flatten; if it rises while training loss keeps falling, the model is overfitting — consider early stopping, regularisation or more data. |
| Learning rate | Verify the schedule is what you intended; a zero or exploding LR explains stalled/diverging runs. |
| Throughput / duration | Compare with expectations; sudden slowdowns suggest data loading, I/O or hardware contention. |
| CPU/GPU utilisation & memory | Low GPU utilisation with high CPU may mean data-loading bottleneck; memory near capacity explains OOMs. |
| Estimated remaining time | Treat as an estimate, not a promise; never present your own guess as fact. |

Explain trends, not isolated numbers. A single low loss value early in training is not evidence of good learning. If validation diverges, name the most likely causes and propose a specific next experiment (e.g. lower learning rate, add weight decay, early stop, more data).

## Running training as a background job

Training must not block the conversation.

1. Create an experiment that captures the configuration (`ai.experiment.create`).
2. Check hardware and scaling reality (`ai.hardware.discover`, `ai.deployment.guidance`) before a large run.
3. Submit with `ai.training.submit`. The job carries the experiment's (or project's) `frameworkId`, so the executor can validate framework compatibility and configuration. The container validates the configuration synchronously with the training executor and returns `validationErrors` (as a failed `validation_failed` result) or warnings plus a `jobId`. Surface warnings and explain what will run before or while submitting.
4. After submission the capability returns immediately with `jobId` and `status: "queued"`/the snapshot. The job runs on its own lifetime, independent of the request or chat. Confirm that training started and continue helping the user.
5. Poll with `ai.training.status` (state, progress, latest telemetry, failure, result) and `ai.training.telemetry` (history with optional limit/after).
6. Control with `ai.training.control`:
   - `cancel` works for any active job; it marks the job `cancelling` and signals the executor. Poll until `cancelled`.
   - `pause` and `resume` only work if `supportsPause` / `supportsResume` are true. Otherwise the container returns `pause_not_supported` / `resume_not_supported` — explain that the executor does not support it and offer cancel instead.
7. Jobs persist under `.aio-ai/runs/{jobId}/`. If the host stops while a job is active, status reports `interrupted` with a structured failure instead of pretending it is still running. Results and partial telemetry remain.

## Failure handling

Job failures are structured (`failure.stage`, `category`, `message`, `diagnostics`, `suggestedActions`). Common categories: out-of-memory (reduce batch size, sequence length or model size), divergence/NaN (lower learning rate, check data), missing file/dataset path, executor exception. Explain the cause in plain language before proposing a retry.

## Honesty about cost

Before training, state what drives cost: model parameters, dataset size, number of epochs, sequence/image resolution, hardware and utilisation. Training large models on CPU may take impractically long; say so. Suggest a short pilot (few steps or a subset) and extrapolate from measured throughput rather than guessing. The container never fabricates time or price estimates.
