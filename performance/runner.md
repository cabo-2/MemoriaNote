# Published performance runner

`tools/MemoriaNote.Performance` measures a published `mn` executable as a black-box process. The
Python [checkpoint workflow](README.md) is the normal operator entry point; the commands below are
for developing or diagnosing the runner itself.

## Describe a run

Publish or extract a supported artifact first, then inspect the selected scenarios without measuring
them:

```console
dotnet run --project tools/MemoriaNote.Performance -- describe \
  --scenario-manifest performance/scenarios/scenario-manifest-v1.json \
  --executable /path/to/publish/mn \
  --artifact-id v0.2.0-linux-x64-self-contained \
  --product-version 0.2.0 \
  --source-commit 3ddede8 \
  --rid linux-x64 \
  --deployment-kind self-contained \
  --artifact-input-kind publish-directory \
  --scenario-support-level v0.2.0 \
  --environment-label linux-reference-1
```

## Run and validate

Use the same options with `run`, add an output path, and validate the generated evidence:

```console
dotnet run --project tools/MemoriaNote.Performance -- run \
  --scenario-manifest performance/scenarios/scenario-manifest-v1.json \
  --executable /path/to/publish/mn \
  --artifact-id v0.2.0-linux-x64-self-contained \
  --product-version 0.2.0 \
  --source-commit 3ddede8 \
  --rid linux-x64 \
  --deployment-kind self-contained \
  --artifact-input-kind publish-directory \
  --scenario-support-level v0.2.0 \
  --environment-label linux-reference-1 \
  --output /path/to/results/v0.2.0-linux-x64.json

dotnet run --project tools/MemoriaNote.Performance -- validate-result \
  --result /path/to/results/v0.2.0-linux-x64.json
```

Use repeated `--scenario <id>` options to select a subset. Dataset-backed scenarios additionally
require `--dataset-manifest`; `--dataset-root` may override the manifest-relative prepared directory.
The runner never downloads a missing dataset.

Tagged scenarios additionally require `--dataset-archive` and `--fixture-descriptor`. The runner
requires the pair together, validates the descriptor against the dataset ID, version, prepared
checksum, scale, and page count, verifies the exact archive SHA-256, and expands
`{datasetArchive}` only after those checks succeed. Fixture-backed runs emit result contract
version 2 with the tagged fixture identity; non-fixture runs continue to emit version 1, and
`validate-result` accepts both versions.

Completion scenarios require `--completion-protocol-version`. Scenarios whose command executable is
`zsh` also require `--zsh-executable`, `--completion-script`, `--zsh-driver`, and `--zsh-version`.
The runner verifies these files before measurement, selects either the published target or zsh for
each manifest command, prepends the published target directory to `PATH`, and records SHA-256
identities for the generated script and zsh executable. The configured protocol version must match
every selected completion expectation.

`--scenario-support-level` is required. A scenario runs only when its `availability` contains the
artifact level. Otherwise the runner records it as `skipped`, including the reason, without running
its arrange or measured commands. Intentional skips do not invalidate the overall run.

For an extracted archive, set `--artifact-input-kind extracted-archive` and pass the original archive
with `--archive` so its SHA-256 is recorded. Use
`performance/scenarios/scenario-manifest-v1.extracted-archive.json`; each manifest explicitly
declares the measured artifact input kind.

## Measurement contract

- Setup, dataset verification, validation, and cleanup are outside the measured interval.
- Timing starts immediately before process creation and stops after process exit and stdout/stderr
  drain.
- Every sample starts a new process.
- One timeout, unexpected exit, or output mismatch invalidates the scenario; failed samples are not
  removed as outliers.
- `standardOutputLineCount`, when present in a scenario expectation, validates the logical row count
  for every warm-up and measured process without becoming a reported performance metric.
- An optional `apiJson` expectation validates strict UTF-8 single-document JSON or NDJSON after the
  measured interval. It checks the API format/version/operation, success outcome, JSON Pointer item
  count, gap-free stream sequence, and exactly one final terminal result.
- An optional `completion` expectation validates output after timing. Provider output must satisfy
  the versioned tab protocol, strict UTF-8 and canonical percent encoding, the 100-candidate and
  256-KiB bounds, the declared candidate kind/count, required values, terminal count, and duplicate
  rejection. The zsh driver captures generated-adapter `compadd` registrations as a NUL-delimited
  stream so shell metacharacters and Unicode remain lossless.
- Valid results retain all raw samples and nearest-rank p50/p95 summaries.
- Machine-specific absolute paths, command output, host names, and user names are not stored in the
  result.

The checked-in `synthetic-small` dataset is for harness correctness only. Representative English and
Japanese tag checkpoints belong to `XCLI-1470`.

## Phase 17 completion checkpoint

The three `completion-scenario-manifest-v1*.extracted-archive.json` manifests are the published
v0.8.0 XCLI-1750 matrix. They reuse the fixed 10,000-page English and Japanese prepared datasets and
their deterministic tagged archive fixtures. Dataset and fixture preparation is outside timing.

The matrix has 32 scenarios and 960 measured samples: provider zero/one/100-candidate cases across
notebook, page name, Page ID, tag, and tag-conditioned page inputs, plus representative `use`, `ls`,
and `cat` invocations through actual zsh. Every scenario performs three unmeasured warm-ups followed
by 30 process-cold measurements with a 5,000 ms per-process timeout. Provider measurements retain
encoded protocol byte counts. zsh measurements retain the lossless registration stream size; the
provider response is internal to the generated adapter and is therefore reported as unavailable.

This checkpoint characterizes end-to-end behavior without introducing a pass/fail latency
threshold. Root-process peak working set is useful within a scenario boundary but is not a complete
process-tree working-set measurement, especially for zsh scenarios that invoke `mn` as a child.

## Prepared dataset identity

Prepared directories use `tree-sha256-v1`: enumerate files recursively, normalize relative path
separators to `/`, sort paths with ordinal comparison, and append the UTF-8 bytes of
`<relative-path>`, one NUL byte, the lowercase SHA-256 hex of the file, and one LF byte for each
entry. The manifest's `prepared.sha256` is the lowercase SHA-256 of that complete byte sequence;
`prepared.totalBytes` is the sum of all file sizes.

## 10,000-page listing and search scenarios

The representative manifests measure baseline `ls --limit 10000` against notebooks populated from
the largest locked English and Japanese scales. For `phase-11` artifacts they also measure a
positional match-all glob, a deterministic no-match glob, and a deterministic no-match `find` that
scans every page body. The `v0.2.0` support level runs only the baseline scenario; the newer
scenarios are recorded as skipped:

| Dataset | Scenario manifest |
| --- | --- |
| `dotnet-docs-en` | `performance/scenarios/scenario-manifest-v1.dotnet-docs-en-pages-10000.extracted-archive.json` |
| `mdn-translated-content-ja` | `performance/scenarios/scenario-manifest-v1.mdn-translated-content-ja-pages-10000.extracted-archive.json` |

Run each manifest with its matching `--dataset-manifest` and full prepared directory as
`--dataset-root`. The runner verifies the complete prepared tree before arranging the scenario; the
manifest resolves the measured scale below that root as `{dataset}/scales/pages-10000`.

Each supported scenario creates a notebook and imports the 10,000 text files once outside the
measured interval. The same closed notebook is reopened by a new CLI process for three unmeasured
warm-ups and 30 measured invocations. The scenario contract applies one 600,000 ms timeout to both
arrange and measured commands. One invalid warm-up or sample invalidates the scenario.

For `phase-14`, the same manifests retain those import baselines and add seven tagged read
scenarios per dataset: tag catalog, common tag, rare tag, two-tag AND, untagged, body plus tag, and
tag projection. Their arrange step restores the verified archive into `benchmark.mnote` outside
measurement. Each command runs with three warm-ups and 30 measurements against reused closed state,
and validates its expected stdout line count.

For `phase-16`, every existing human condition remains available and has an explicit comparison
identity. `pages.list` and `pages.find` add API single-document and API stream variants;
`tags.list` adds an API single-document variant. The generic manifest pairs human `status` with API
`workspace.status`. The complete representative session is 67 scenarios with 2,010 measured
samples. Comparison identity is stored in each result so reports do not infer pairings from scenario
ID suffixes.

Use `describe` before `run` and inspect the manifest to confirm the dataset ID and scale,
`warm-reopen` cache mode, `reuse-state` reset policy, repetitions, and timeout. Representative runs
remain local-only; CI validates the manifest and locked dataset contracts and executes `ls` glob and
`find` against a two-page synthetic fixture with 20 samples each.
