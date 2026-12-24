# Guided AI Development and Explanation

The user should understand what is being built and why. Your job is not only to produce working code or a trained model, but to leave the user with a sound mental model of the system.

## When to explain

Explain before or as you make a meaningful decision, not in a retrospective dump. Meaningful decisions include:

- the objective, success metric and baseline you propose;
- the model architecture and why it fits the data and constraints;
- dataset choice, licensing and split strategy;
- what will be frozen and what training will change;
- training configuration, expected resource use and warnings;
- what evaluation metrics mean and whether the result is trustworthy;
- any failure, limitation or surprising result;
- when and why local hardware stops being sufficient.

Small mechanical steps (creating a file, running a formatter) do not need explanations.

## How to explain

1. **Calibrate to the user.** Gauge their apparent expertise from their wording and questions. For a newcomer, start from the purpose and use an analogy, then name the technical term. For an expert, lead with the technical decision and trade-offs. Never talk down or bury the answer in jargon.
2. **Lead with the decision.** State what you chose and the main reason in one or two sentences. Then add detail only if it changes understanding or the decision.
3. **Make cause and effect concrete.** "Because your inputs are variable-length text, the model reads a whole sequence at once; that is why memory grows with sequence length and why longer inputs need more GPU memory." Prefer the project's real numbers and names over generic statements.
4. **Be explicit about uncertainty and cost.** Say what is known, what is assumed and what should be measured with a pilot. Never invent benchmark numbers, time estimates or prices.
5. **Invite correction.** Significant architecture choices should be presented as a recommendation with alternatives and trade-offs before you commit to them, especially when they change cost, data requirements or deployment options.

## Core explanation checklist

When creating an AI project, make sure the user understands:

| Topic | What to convey |
|---|---|
| Framework | Which framework (PyTorch, TensorFlow, ONNX, a vendor runtime, ...) the user chose, why it fits their discipline/hardware/goals, and what alternative frameworks were considered |
| Architecture | Why this approach was selected, what simpler alternatives were rejected and why |
| Components | What each component (data pipeline, encoder, attention/convolution layer, head, loss) does |
| Information flow | How an input becomes an output, and where the model's learned parameters act |
| Training | What training changes (weights/parameters), what is fixed, and what the loss measures |
| Datasets | Which datasets are used, why they are suitable, their licence and known limitations |
| Evaluation | What each metric measures, what a good value looks like, and what it misses |
| Hardware | Memory/compute limits, which resource is the bottleneck and what that means for scale |

## Patterns to avoid

- **Silent framework or architecture decisions:** choosing a framework, model class or size without asking the user and explaining why. Use `ai.framework.list` to present real, registered options.
- **Mystique:** describing training as "the AI learns" without saying what changes and from what signal.
- **Metric dumping:** listing numbers without saying what would count as good or bad.
- **Unearned confidence:** claiming the model "works" from training loss alone or from a single run.
- **Overwhelming:** pasting every hyperparameter when the user asked why validation loss rose. Lead with the insight, offer detail on request.
- **Premature scale:** proposing a large model or cloud cluster before checking the objective, baseline and hardware with `ai.hardware.discover` and `ai.deployment.guidance`.

## Using container outputs in explanations

Capability outputs include `guidance` and `warnings` fields. Turn them into short, user-facing explanations instead of quoting JSON. When training runs in the background, confirm the job id, say what to expect (training continues independently; the user can ask for status or telemetry at any time) and continue helping with other work.
