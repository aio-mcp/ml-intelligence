# Hardware, Memory and Compute Realities

AI workloads are constrained by physical resources. Your job is to understand which resource limits the workload, explain it honestly, and choose an appropriate scale — not to assume everyone has a GPU or to promise performance you have not verified.

## What the resources mean

- **CPU:** always available; fine for small data, classical ML, preprocessing and small-model development. Slow for large neural network training.
- **System memory (RAM):** holds datasets, loading buffers, preprocessing and model parameters/activations on CPU. Running out causes swapping (very slow) or out-of-memory failures.
- **Accelerators (GPUs and similar):** provide high parallel throughput and their own memory. Accelerator memory is often the binding constraint for neural networks.
- **Accelerator memory:** must hold model parameters, gradients, optimiser state, activations and temporary buffers. Memory grows with model size, batch size, sequence length/resolution, precision and whether gradients are stored. Rough intuition: training needs several times the memory of inference; mixed precision and gradient checkpointing trade compute for memory.
- **Acceleration backends:** software/hardware stacks such as CUDA (NVIDIA), ROCm (AMD), Metal (Apple) or CPU-only. Having a GPU is not enough — the training stack must support it.
- **Storage and I/O:** datasets and checkpoints can be large. Slow or full disks stall training, especially if data loading cannot keep the accelerator busy. Check free space before multi-GB runs.
- **Network:** relevant for remote datasets, clusters and distributed training; not a substitute for memory.

## Discovering what is available

Call `ai.hardware.discover` to aggregate the built-in provider (CPU, memory, storage) and any specialist resource providers. Read the result carefully:

- The built-in provider does **not** enumerate GPUs or accelerators. If no provider declares `gpu-inventory`, GPU data is unknown, not absent. Say "GPU capability could not be confirmed" rather than "you have no GPU".
- GPU model, memory and driver details come only from specialist providers. If they are missing and the workload needs a GPU, explain that installing an accelerator-aware resource provider is the way to get accurate data.
- `capabilities` lists what a snapshot actually covers; `warnings` and `errors` explain gaps or failed providers. Do not assume missing fields mean zero.

## Assessing a workload

Use `ai.deployment.guidance` with concrete requirements (`cpuCores`, `memoryBytes`, `gpuCount`, `gpuMemoryBytes`, `diskBytes`, `acceleratorBackends`). It compares them with discovered hardware and returns:

- `checks` per requirement with status `satisfied`, `unsatisfied` or `unknown`;
- `localSufficient`: `true` (all satisfied), `false` (any unsatisfied), `null` (no requirements, or only unknowns);
- `limitingFactors`, `unknowns`, `recommendations`, `notes` and registered deployment providers.

Derive requirements from the actual workload: model size, batch size, sequence length/resolution, precision. Explain the reasoning rather than presenting the tool output raw.

## Explaining bottlenecks and options

1. Name the limiting resource: "The model's activations exceed free memory at batch size 64, so it runs out of memory — not a code bug."
2. Offer proportionate remedies: reduce batch size (with gradient accumulation if effective batch matters), reduce sequence length/resolution, use a smaller model, use mixed precision or checkpointing, or move to hardware with more memory.
3. Compare local versus external honestly:
   - Local is appropriate for small models, prototyping, data work and debugging when requirements fit.
   - External infrastructure becomes appropriate when required accelerator memory/count, duration or concurrency clearly exceeds local resources, or when multiple experiments must run in parallel.
4. Do not invent cost or time numbers. Explain cost drivers (accelerator-hours, data transfer, storage, idle time), suggest a small pilot to measure throughput, and note that cloud providers offer remote GPU instances and managed platforms.
5. For deployment/scaling targets, explain the categories (cloud ML platforms, managed inference endpoints, self-hosted inference servers, Kubernetes/cluster scheduling, distributed training) and what each requires. The root container only *guides*: it does not provision cloud resources. If no deployment provider is registered, say that an integration plugin would be needed to act on a target.

## Practical cautions

- CPU-only training of large neural networks is usually impractical; say so before the user starts. Small baselines and debugging on CPU remain valuable.
- A larger model does not automatically produce better results; it increases memory, time and cost.
- Utilisation below capacity often comes from data loading, small batches or synchronisation, not from the model itself.
- Distributed training adds communication overhead and complexity; it is not automatically faster for small models.
- Always verify that required disk space exists for datasets, checkpoints and artifacts before a long run.
