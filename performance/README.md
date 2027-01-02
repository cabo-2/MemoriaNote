# MemoriaNote performance checkpoint workflow

`performance/scripts/checkpoint.py` is the operator entry point for published performance
checkpoints. It prepares the fixed inputs, runs the .NET performance harness, validates the results,
and generates an English Markdown report. Python does not perform timing; the .NET runner remains
the source of raw samples and summaries.

Representative measurements are local-only diagnostics. GitHub Actions runs bounded Python tests
and a two-page .NET workflow test for the `ls` glob and `find` scenarios. CI does not download
public datasets or release artifacts.

## Requirements

- Python 3.10 or later.
- The .NET 10 SDK.
- A native Linux or Windows x64 host. The Phase 17 completion checkpoint additionally requires
  `zsh` on Linux.
- Network access for `prepare`. The `run` and `report` commands are offline.

Generating profiles for a published release additionally requires Bash, an authenticated GitHub
CLI (`gh`), and network access. The checkpoint commands themselves do not depend on `gh`.

The workflow rejects unsupported operating systems, an architecture or RID mismatch, and an
artifact profile for the other operating system. Run all commands from the repository root and use
the profile matching the host:

| Release | Host | Artifact profile |
| --- | --- | --- |
| `v0.2.0` | Linux x64 | `performance/artifacts/v0.2.0-linux-x64.json` |
| `v0.2.0` | Windows x64 | `performance/artifacts/v0.2.0-win-x64.json` |
| `v0.2.1` | Linux x64 | `performance/artifacts/v0.2.1-linux-x64.json` |
| `v0.2.1` | Windows x64 | `performance/artifacts/v0.2.1-win-x64.json` |
| `v0.3.0` | Linux x64 | `performance/artifacts/v0.3.0-linux-x64.json` |
| `v0.3.0` | Windows x64 | `performance/artifacts/v0.3.0-win-x64.json` |
| `v0.4.0` | Linux x64 | `performance/artifacts/v0.4.0-linux-x64.json` |
| `v0.4.0` | Windows x64 | `performance/artifacts/v0.4.0-win-x64.json` |
| `v0.5.0` | Linux x64 | `performance/artifacts/v0.5.0-linux-x64.json` |
| `v0.5.0` | Windows x64 | `performance/artifacts/v0.5.0-win-x64.json` |
| `v0.6.0` | Linux x64 | `performance/artifacts/v0.6.0-linux-x64.json` |
| `v0.6.0` | Windows x64 | `performance/artifacts/v0.6.0-win-x64.json` |
| `v0.7.0` | Linux x64 | `performance/artifacts/v0.7.0-linux-x64.json` |
| `v0.7.0` | Windows x64 | `performance/artifacts/v0.7.0-win-x64.json` |
| `v0.8.0` | Linux x64 | `performance/artifacts/v0.8.0-linux-x64.json` |
| `v0.8.0` | Windows x64 | `performance/artifacts/v0.8.0-win-x64.json` |
| `v0.9.0` | Linux x64 | `performance/artifacts/v0.9.0-linux-x64.json` |
| `v0.9.0` | Windows x64 | `performance/artifacts/v0.9.0-win-x64.json` |
| `v1.0.0` | Linux x64 | `performance/artifacts/v1.0.0-linux-x64.json` |
| `v1.0.0` | Windows x64 | `performance/artifacts/v1.0.0-win-x64.json` |

The v0.9.0 and v1.0.0 profiles register the published Native AOT artifacts for future
comparisons. Both releases use the existing `phase-17` scenario support level. No performance
checkpoint was run for either release as part of XCLI-1940.

## Generate release artifact profiles

After a release is published and its final assets are available, generate both host profiles from
the repository root:

```console
bash performance/scripts/generate-release-artifact-profiles.sh v1.0.0 phase-17 native-aot
```

The script rejects drafts and prereleases, validates the remote tag commit and tagged product
version, downloads the two archives and `SHA256SUMS`, and verifies both archive checksums. Downloads
are stored under `performance/.cache/artifacts/v1.0.0/download/`; the generated profiles are stored
under `performance/artifacts/`.

The second argument is the explicit scenario support level recorded in both generated profiles.
It must match the `availability` value of scenarios supported by that release.
The optional third argument records the deployment kind and defaults to `self-contained`; pass
`native-aot` for Native AOT releases such as `v1.0.0`.

A matching cache or profile is reused without modification. Existing content that differs from the
published release is an error and is never overwritten. The script supports later stable release
tags with the same archive naming and profile contract.

## Test the workflow

The bounded unit tests cover Linux and Windows workflow branches with synthetic inputs:

```console
python -m unittest discover --start-directory performance/scripts/tests --pattern "test_*.py"
```

## Prepare inputs

Restore solution dependencies, prepare the English and Japanese datasets, and cache the official
release archive:

```console
python performance/scripts/checkpoint.py prepare \
  --artifact-profile performance/artifacts/v0.8.0-linux-x64.json
```

PowerShell accepts the same arguments when the command is entered on one line or written with its
line-continuation syntax. Use the Windows profile on a Windows host.

`prepare` is the only command that may use the network. Valid datasets and artifacts are reused. A
checksum or identity mismatch is an error: the workflow neither replaces the cached input nor
continues into a measurement.

Use `--artifact-input` to supply an already downloaded archive. Its bytes must still match the
profile checksum. Future local publish-directory profiles use the same option; machine-specific
paths are not stored in checked-in profiles.

## Run a checkpoint

Run the generic, English, and Japanese manifests as one checkpoint session:

```console
python performance/scripts/checkpoint.py run \
  --artifact-profile performance/artifacts/v0.8.0-linux-x64.json \
  --roadmap-id XCLI-1750 \
  --description "v0.8.0 zsh completion performance checkpoint" \
  --environment-label linux-reference-1
```

`run` is offline. It verifies both datasets and the archive, builds the already restored solution in
`Release`, safely extracts the artifact into a new temporary directory, checks `mn --version`, and
runs and validates every configured manifest.

The `phase-17` profile selects the completion checkpoint matrix instead of the earlier command/API
matrix. It generates `_mn` once from the published artifact outside all measured intervals, records
the generated script and installed zsh identities, and measures 32 scenarios with three warm-ups
and 30 samples each. The matrix covers 0, 1, and 100 candidates; empty and selective prefixes;
notebook, page name, Page ID, tag, and tag-conditioned page semantics; and three representative
actual-zsh presentation paths. Only the Linux profile can run this checkpoint. The Windows profile
is retained as the authenticated published-artifact definition and is rejected for Phase 17
measurement because actual zsh is part of the required boundary.

Provider samples include published-process startup, bounded query, and protocol framing. Actual-zsh
samples additionally include zsh startup, generated-script decode, provider invocation, and
candidate registration. Candidate validation, fixture restoration, completion-script generation,
and report rendering are outside timing. The runner records provider encoded bytes, captured stdout
bytes, and root-process peak working set; peak working set does not aggregate child processes.

For the `phase-14` and `phase-16` profiles, `run` also materializes one tagged archive v1/CM2 fixture from each
already verified 10,000-page prepared dataset. Fixture generation and `notebooks restore` are
outside measured intervals. The archive is reused by all tagged scenarios for that dataset, while
its descriptor, archive checksum, dataset identity, scale, and page/tag statistics are verified by
the runner. Temporary fixture bytes are removed with the session work directory unless
`--keep-temporary` is specified.

The `phase-16` full run contains 67 scenarios: the startup reference, ready-workspace human/API
pair, and 32 human/API scenarios for each fixed English and Japanese dataset. API single-document
and NDJSON output is parsed after timing and checked for its operation, success outcome, logical
item count, and stream terminal contract.

### Select scenarios for diagnosis

Omitting selectors runs the complete checkpoint and records the session as `full`. The following
repeatable selectors create a `partial` diagnostic session:

```console
# Every API v1 scenario.
python performance/scripts/checkpoint.py run <required-options> \
  --scenario-group api-v1

# Human, API single, and API stream variants of one logical condition.
python performance/scripts/checkpoint.py run <required-options> \
  --condition pages-list-all

# One exact scenario.
python performance/scripts/checkpoint.py run <required-options> \
  --scenario pages-list-all-api-stream.dotnet-docs-en.extracted-archive
```

Repeated values of the same selector are combined with OR. Different selector kinds are combined
with AND. Available groups currently include `startup-reference`, `human-cli`, `api-v1`,
`api-single`, and `api-stream`. Future checkpoint families can add groups without changing the
workflow command contract. A partial report shows `N/A` for a human-relative delta when the
matching human variant was not selected.

Each artifact profile declares one scenario support level. Scenarios whose `availability` does not
contain that level are skipped before arrange or measured commands start. The result and report
retain the explicit skip reason; a supported scenario failure is still an invalid checkpoint.

Raw results and `session.json` are written under a new
`performance/results/<roadmap-id>/<session-id>/` directory. Existing sessions are never replaced. Use
`--keep-temporary` only when the isolated workspace is needed for troubleshooting.

## Generate the report

Use the session path printed by `run`:

```console
python performance/scripts/checkpoint.py report \
  --session performance/results/ecli-1010c/<session-id>/session.json
```

The default report path is
`performance/reports/<roadmap-id>/<session-id>.md`. The `performance/reports/` directory contains
local generated output and is not tracked by Git. The English report contains the minimum
environment, artifact, runner, manifest, dataset, tagged fixture, scenario summary, stdout byte,
peak working set p50, and human-relative latency delta fields that
can be derived automatically. It excludes raw samples, command output, host names, user names, and
machine-specific absolute paths. Result and report output paths must be new unless a different new
path is selected.

For completion sessions, the report also includes protocol/script/zsh identities and a dedicated
table for semantic input, provider versus zsh boundary, prefix class, candidate kind and count,
p50/p95 latency, provider response bytes, captured stdout bytes, and peak working set p50. XCLI-1750
is a post-release characterization: the report records limitations and observed behavior but does
not apply a new fixed latency threshold or reopen the v0.8.0 release gate.

Use `--output <path>` when a different new report path is required. A reviewed report intended to
become canonical documentation can therefore be generated explicitly outside the ignored directory.

## Internal component documentation

The Python workflow is the supported operator path. Maintainers working on its underlying .NET
components can consult the [performance runner](runner.md) and
[dataset preparation](dataset-preparation.md) references.
