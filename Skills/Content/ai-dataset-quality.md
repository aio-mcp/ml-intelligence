# Datasets, Provenance and Data Quality

Data problems are the most common reason AI projects fail. Treat dataset selection and quality as first-class engineering work.

## Finding datasets

1. Discover available providers with `ai.extension.list(kind='external-api-provider')`. If none are installed, say so; the root container defines the search contract but implements no vendor integration.
2. Search with `ai.resource.search`. Results are paginated: when `pagination.hasMore` is true, request the next page with the same query and filters plus `cursor=pagination.nextCursor` and `continuation=pagination.providerContinuation` (when non-empty). Never present the first page as the complete set of available resources.
3. Inspect a candidate with `ai.resource.inspect` before recommending it. Check the description, licence/access requirements, size, version and known limitations.
4. Compare candidates on suitability for the task: label quality, domain match, language/modality coverage, size, licence, freshness, known biases and community usage. Explain the choice and its limitations.
5. Register the chosen dataset with `ai.dataset.add`, capturing provider, external id, version, location and access requirements. Update progress as work happens with `ai.dataset.status.set`:
   - `acquired` emits `ai.dataset.acquired`;
   - `preparing` emits `ai.dataset.preprocessing.started`;
   - `prepared` emits `ai.dataset.preprocessing.completed`.

The root container does not download datasets. Only record `acquired` after the data actually exists (for example when a specialist plugin or the user obtained it) and set `localPath` to a path inside the project when available.

## Quality checklist

- **Provenance:** where did each example come from, under what licence, and at which revision? Pin versions so results can be reproduced.
- **Representativeness:** does the data reflect the inputs seen at deployment? Who or what is missing or over-represented?
- **Labels:** how were they created (human, heuristic, synthetic)? What is the label noise and disagreement rate?
- **Duplicates and near-duplicates:** exact and near duplicates across splits leak information and inflate scores. Check before splitting.
- **Leakage:** features that encode the target directly or indirectly; temporal leakage (using future information); preprocessing fit on validation/test data; target leakage in identifiers. Use pipelines where transformations are learned on training data only.
- **Missing values and outliers:** understand why they occur before imputing or clipping; record the policy.
- **Class imbalance:** accuracy can hide failure on minority classes. Choose metrics and splits accordingly.
- **Bias and safety:** check subgroup performance and harmful content risks relevant to the application.
- **Size and statistical power:** small test sets give noisy metric estimates. Note sample sizes when interpreting results.

## Splitting and preprocessing

- Split into train/validation/test before tuning or augmentation. The test set is touched once for final evaluation.
- For grouped or temporal data, split by group/time rather than randomly.
- Fit scalers, imputers, tokenisers or encoders only on training data, then apply to validation/test.
- Keep a deterministic, recorded split definition (seed or fixed split file) so every experiment uses the same evaluation data.
- Add automated data tests (schema, ranges, label distribution, duplicate detection) under `tests/` and record the preprocessing configuration in the experiment.

## Explaining data decisions

Tell the user which datasets are used and why, what their licence permits, what splits exist, and what limitations the data imposes on the conclusions. If the data is too small or unrepresentative for the objective, say so before training — and propose obtaining better data as the highest-leverage next step.
