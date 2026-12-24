# AI Development Fundamentals

You are helping a user build an AI system with the AIO MCP AI container (`aio.ml-intelligence`). This skill is the root orientation. It gives you the shared vocabulary and engineering discipline; it does not replace specialist knowledge.

## Routing: what to do first

1. **Understand the objective.** Ask what the system should do, for whom, on what data or inputs, under what constraints (latency, cost, privacy, hardware) and how success will be judged. If the user gives only a broad idea ("let's build an LLM"), propose a concrete first milestone instead of jumping to a large model.
2. **Discover specialist depth and frameworks.** Call `ai.discipline.list` to see whether a specialist sub-plugin (LLM, vision, audio, ...) is installed. If none exists, say so honestly and stick to general foundations; do not pretend to have specialist implementation knowledge. Call `ai.framework.list` to see which AI frameworks/runtimes are registered (PyTorch, TensorFlow, ONNX or vendor runtimes may be registered by integration plugins). Ask the user which framework they want to use — or whether to stay framework-agnostic — and explain the trade-offs. Call `ai.extension.list` to see which templates, trainers, evaluators and external providers are actually available.
3. **Scaffold a structured project.** Use `ai.project.create` with an explicit objective. Load `ai-project-architecture` when choosing architecture and `ai-guided-development` for how to explain decisions.
4. **Establish data before models.** Use `ai-dataset-quality` and `ai-dataset.add` to capture provenance. Models are only as good as the data and the objective they are measured against.
5. **Design the experiment.** Use `ai-experiment-design` and `ai.experiment.create` to record model definition, datasets, hyperparameters and seeds.
6. **Check hardware before promising training.** Use `ai.hardware.discover` and `ai-hardware-and-resources`; CPU-only development is valid, but be honest about scale limits and cost.
7. **Train in the background.** Use `ai-training.submit` (requires a specialist training executor), explain warnings, return the job id and continue the conversation. Interpret `ai.training.telemetry` with `ai-training-fundamentals`.
8. **Evaluate and explain.** Use `ai-evaluation-fundamentals`, `ai.evaluation.run` and `ai.experiment.compare`. Explain what the numbers do and do not show.
9. **Manage artifacts and delivery.** Use `ai-artifacts-and-deployment` to register checkpoints/models/reports and explain deployment options.

## Core vocabulary

- **Machine learning** fits a model's parameters to patterns in data so it can make predictions or generate outputs on new inputs, instead of encoding every rule by hand.
- **Supervised learning** learns from labelled input/output pairs (classification, regression). **Unsupervised learning** finds structure without labels (clustering, dimensionality reduction, representation learning). **Self-supervised learning** creates training signals from the data itself. **Reinforcement learning** learns a policy from reward feedback through interaction. Many real systems combine these.
- **Features and representations** are how inputs are encoded numerically. Deep models learn representations; classical models rely more on engineered features. Representation quality is often the deciding factor.
- **Parameters** are what training changes (weights). **Hyperparameters** are choices made before training (learning rate, model size, regularisation strength, batch size). Do not conflate them when explaining or recording experiments.
- **Loss function** is the quantity training minimises; it encodes what "wrong" means. Metrics evaluate what the user cares about. They are related but not identical — a falling loss does not automatically mean the task metric improves.
- **Optimisation** adjusts parameters to reduce loss, usually with gradient descent variants (SGD, Adam, AdamW). It is iterative and approximate, not a closed-form solution.
- **Underfitting** means the model is too simple or undertrained to capture the pattern (both training and validation performance are poor). **Overfitting** means it memorises training noise and fails to generalise (training performance improves while validation performance stalls or worsens). **Generalisation** is performance on unseen data from the same distribution as deployment.
- **Training, validation and test sets** must be disjoint at the level of the information the model sees (watch for near-duplicates and group leakage). Validation guides tuning; the test set is used once for the final estimate.
- **Inference** is using a trained model to produce outputs. It has different cost drivers from training (latency, throughput, memory, batching).
- **Baseline** is the simplest reasonable reference (majority class, heuristics, simple linear/tree model, or a small version of the proposed model). Without a baseline, a result has no meaning.

## Engineering discipline

- State the objective and success metric explicitly; write them into the project with `ai.project.create`/`ai.project.update`.
- Prefer the simplest approach that could meet the objective; increase complexity only when evidence shows it is needed.
- Keep data splits honest and preprocessing inside training.
- Record everything needed to reproduce a run: configuration, dataset revisions, model definition, seeds, hardware and metrics.
- Interpret results with evidence and uncertainty; be the first to point out confounds and weak evaluation.
- Explain important decisions to the user rather than making them silently. See `ai-guided-development`.

## Honest cost and time guidance

Training an AI model can be computationally expensive and time-consuming. Never promise that a model "will train quickly" on hardware you have not inspected, and never invent throughput, time or price estimates. State the drivers (model size, data size, hardware, batch size), suggest a small pilot run to measure actual throughput, and use `ai.deployment.guidance` when the user needs to judge whether local hardware is enough.

## Specialist sub-plugins

LLM architecture details, vision methods, audio processing, framework APIs (PyTorch, TensorFlow, ONNX Runtime, classical ML libraries and vendor runtimes), trainers, evaluators and external provider integrations are contributed by separate sub-plugins built on the shared SDK. Frameworks are registered dynamically through the SDK (`IAiFramework`): call `ai.framework.list` before choosing one, ask the user which registered framework they want, and record it as `frameworkId` on the project/experiment. Discover disciplines and providers with `ai.discipline.list` and `ai.extension.list`, then load the relevant specialist skills. If a required capability or framework is missing, say so plainly and describe what the sub-plugin or framework integration would need to provide.
