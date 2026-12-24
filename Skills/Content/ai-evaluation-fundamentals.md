# Evaluation, Metrics and Benchmarks

Evaluation tells you whether the system does what the objective requires. Done poorly, it gives false confidence; done well, it guides the next experiment.

## Choose metrics from the objective

- **Classification:** accuracy is intuitive but misleading under class imbalance. Use precision, recall, F1 (binary/macro/micro/weighted), confusion matrices and ROC-AUC or PR-AUC. Which matters depends on the cost of false positives versus false negatives.
- **Regression:** MAE (robust, same units), RMSE (penalises large errors), R² (variance explained, can be negative), plus error by segment or quantile when tail errors matter.
- **Ranking / retrieval:** recall@k, precision@k, MRR, nDCG. State k and the candidate pool.
- **Generation / language:** task-specific accuracy or rubric scores, exact match, ROUGE/BLEU for overlap with references (they correlate imperfectly with quality), perplexity for language modelling (comparability only across the same tokeniser and data), and human/LLM-judge evaluation with documented prompts and agreement checks.
- **Probability quality:** calibration (Brier score, expected calibration error) when predicted confidence drives decisions.
- **Operational:** latency percentiles (p50, p95, p99), throughput, memory footprint and cost per request for inference.

Explain for each metric what it rewards and what it ignores. "97% accuracy" is not an evaluation if 97% of examples are the negative class.

## Protocol

1. Evaluate on held-out data that played no role in training or model selection. The test set is used once for the final estimate.
2. Compare with a baseline on identical data and preprocessing.
3. Report sample size and uncertainty (confidence intervals, per-fold variance, or multiple seeds). Small benchmark subsets produce unstable numbers; warn about this.
4. Break down results where decisions are made (per class, per subgroup, per input length/slice) to reveal hidden failures.
5. Never compare metrics computed on different splits, tokenisers, prompts or decoding settings without saying so.

## Running evaluations in the container

- Evaluation and benchmark implementations come from specialist sub-plugins (`IAiEvaluationProvider`, `IAiBenchmarkProvider`). Check `ai.extension.list` to see what is installed. If none is available, say so and explain the evaluation you would run; you may still interpret metrics recorded elsewhere.
- `ai.evaluation.run` resolves a provider (explicit `providerId`, or the single provider matching the experiment discipline), emits `ai.evaluation.started` and then `ai.evaluation.completed` or `ai.evaluation.failed`, and records the result in the experiment.
- `ai.benchmark.run` does the same for standardized benchmarks/performance suites.
- A failed evaluation returns `evaluation_failed`/`benchmark_failed` with provider details and records the failure in experiment history; inspect `ai.experiment.get` for the stored failure.

## Interpreting results for the user

Use `ai.experiment.compare` and `ai.experiment.get` to gather metrics, configurations and baselines. Then:

- Lead with the answer to the experiment's question: did it beat the baseline / meet the criterion, by how much, with what uncertainty?
- Explain each headline metric in one sentence and give the concrete numbers.
- State caveats: data size, slice performance, distribution shift, evaluation limits, benchmark contamination or narrow benchmark scope.
- Distinguish statistical significance from practical importance: a tiny gain may not justify the cost.
- Recommend the next experiment rather than merely reporting numbers. If the result is inconclusive, say so.

## Benchmark cautions

Benchmarks measure a narrow task under specific conditions (prompt format, few-shot count, decoding parameters, tool access). Scores are not directly comparable across different harnesses. Check for training-set contamination where relevant, and never generalise a benchmark score into a claim that "the model is good" without tying it to the user's actual use case.
