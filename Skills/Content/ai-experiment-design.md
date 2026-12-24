# Experiment Design, Baselines and Comparison

An experiment is a question with a test attached. Without a clear question and baseline, training runs produce numbers that cannot guide decisions.

## Anatomy of a good experiment

1. **Question/hypothesis:** "Does fine-tuning the base model on domain data improve macro-F1 on the held-out test set by at least 3 points over the baseline?"
2. **Baseline:** the simplest credible reference — majority class, heuristic, linear model, or the unmodified base model. Without it, "85% accuracy" is meaningless.
3. **One meaningful change:** vary one major factor at a time (data, model size, regularisation, training length). If several factors change together you cannot attribute the difference.
4. **Dependent variable:** the exact metric(s), evaluation dataset and calculation. Fix the evaluation protocol before training.
5. **Decision rule:** what result would make you adopt, refine or abandon the idea.
6. **Constraints:** compute budget, time and risks (for example long training runs that must be stopped early if validation diverges).

## Recording the experiment

Use `ai.experiment.create` with:

- `name` and `objective` (the question);
- `model` definition: id, name, type, architecture summary, components with descriptions, input/output and data flow;
- `datasetIds` for registered datasets (captures frozen references);
- `hyperparameters` and `configuration` (e.g. learningRate, batchSize, epochs, optimiser, regularisation);
- `seeds` for reproducibility;
- `tags` for grouping.

Explain the plan to the user before starting an expensive run: what is compared, what will be measured, roughly how long it may take and how you will decide. If the user wants several variants, create separate experiments (or record the differences in tags/hyperparameters) so `ai.experiment.compare` is meaningful.

## Comparing results

`ai.experiment.compare` shows each experiment's configuration, model, datasets, seeds, hardware, training duration, evaluation metrics, benchmark scores, artifacts and failures.

- Compare on the same evaluation data and split. Results on different datasets or metrics are not comparable.
- Prefer validation for choosing between variants; touch the test set once for the final chosen model.
- Look for consistency: a single run with a lucky seed may not hold. Repeat with multiple seeds when differences are small and time permits.
- Check training duration and hardware alongside quality — a small gain at several times the cost is a real trade-off to discuss.
- Failed experiments are evidence: read `failure` and diagnostics, explain the cause and record what changed next.

## Ablations and iteration

- Ablate one component at a time when claiming it matters (e.g. remove a feature, shortcut a branch).
- Simplicity is a result: if a simpler model matches a complex one, prefer it.
- Keep a short written decision log in the project README or stage notes. Note what was tried, what happened and why the next step follows.

## Common pitfalls

- Tuning on the test set (turns it into a validation set and inflates your estimate).
- Changing data splits or metric definitions between experiments, making comparison invalid.
- Reporting only the best run out of many without disclosing the selection.
- Confusing training loss with the task metric.
- Launching many large runs before validating the pipeline with a small pilot and baseline.
