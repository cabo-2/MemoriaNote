# Memoria Note release artifact verification

This document is the repeatable operator checklist for Memoria Note release
artifacts. It covers automated artifact smoke tests and the manual checks that
must be completed before a draft GitHub Release is published.

The supported release targets are the Native AOT `linux-x64` and `win-x64`
archives. macOS, Arm, framework-dependent deployment, managed self-contained,
ReadyToRun, installers, and package managers are outside the release support scope.
The Linux package is built on Ubuntu 24.04 and supports Ubuntu 24.04 or later;
the Windows package supports x64 Windows versions supported by .NET 10.

## Automated verification

The common runner is `.github/scripts/verify-release-artifacts.py`. Its
`smoke` mode requires an explicit executable path and never falls back to a
build output. Its `package` mode consumes the package result contract,
validates and cleanly extracts the archive, checks its manifest and public documentation against the source commit,
and runs the same smoke scenarios
against both the publish directory and the extracted archive.

The smoke scenarios cover:

- version, help, and parser-error process contracts;
- CLI API v1 JSON framing, exit-status agreement, representative read/write/maintenance operations,
  and `pages.find` NDJSON sequencing;
- a workspace path containing spaces and Unicode;
- `create`, `use`, `new`, `ls`, and `cat` with an isolated editor helper;
- page-tag creation, catalog, filtering, projection, mutation, repair, and archive round-trip;
- single-file `put`/`get`, multi-extension import, default export, and legacy name
  mappings;
- `notebooks check`, schema v2 migration rejection, `notebooks repair`, and repaired-content
  verification;
- file-based archive v1 backup and restore;
- zsh completion encoding, full dynamic workflow coverage, failure fallback, and actual zsh 5.9
  adapter execution;
- PowerShell completion encoding, `TabExpansion2`, static and tag-aware dynamic candidates, native
  path and application completion, failure fallback, repeat registration, and actual `pwsh` 7.6 or
  later on Linux and Windows;
- Linux cross-shell conformance of provider kind, value, display, description, and order after
  applying only the documented zsh and PowerShell presentation rules;
- Native AOT executable format, absence of managed runtime files, and RID-specific SQLite native
  dependencies;
- source commit, manifest schema and identity, exact public documentation bytes, relative links
  and anchors, deterministic archive metadata, and safe extraction;
- executable startup with a missing or corrupt release manifest.

Every scenario redirects application data, temporary files, workspace state,
and .NET CLI state beneath a unique temporary root. Successful runs remove the
root. Failed runs preserve it by default and report the command, exit code,
standard output, standard error, and retained path. CI passes
`--cleanup-on-failure` because hosted-runner storage is temporary.

### Ordinary CI trigger

The normal CI workflow runs native package verification for pull requests,
pushes to `main`, and manual `workflow_dispatch` runs. It uses the synthetic
tag `v0.0.0`, does not create or push a Git tag, does not call the GitHub
Release API, and does not upload an Actions artifact.

This verification remains an ordinary CI regression gate. The tag-only release
workflow repeats the native package and artifact-smoke checks with the actual
normalized release version before it uploads either archive.

### Tag-triggered draft Release

Pushing a tag in strict `v<major>.<minor>.<patch>` form runs
`.github/workflows/release.yml`. The workflow rejects a tag whose version does
not match `MemoriaNoteProductVersion`, whose event revision does not resolve to
the tagged commit, or whose commit is not contained in `main`. Lightweight and
annotated tags are both resolved to their commit before these checks.

After native release builds and the full test suite succeed on Ubuntu and
Windows, the workflow creates or reuses a draft GitHub Release. When the tagged source includes
`.github/release-notes/<tag>.md`, the draft starts with those release-specific notes, followed by
the release evidence checklist and GitHub-generated change summary. Each native job
packages its RID, verifies the publish directory and clean archive extraction,
and uploads only the verified archive. The final job downloads both archives
from the draft, verifies both distributions against the same validated source commit, regenerates
`SHA256SUMS` from those downloaded bytes, and uploads it. No Actions artifact is used for transfer or storage.

A rerun reuses an existing draft and replaces same-named platform assets only
after local verification succeeds. Preparing or finalizing a rerun removes an
old `SHA256SUMS` before assets can change, so a partial failure cannot leave a
stale checksum presented as current. The workflow refuses to modify a
published Release and never publishes a draft automatically.

### Local tooling environment

Use Python 3.12 or later and Git in addition to the .NET SDK, Native AOT build tools and supported
shells. Create a virtual environment from the repository root and install the pinned release-tooling
requirements. These dependencies are used by the build and verification scripts only.

On Linux:

```bash
python3 -m venv artifacts/release/.venv
source artifacts/release/.venv/bin/activate
python -m pip install -r .github/scripts/release-requirements.txt
```

On Windows, from PowerShell:

```powershell
python -m venv artifacts/release/.venv
.\artifacts\release\.venv\Scripts\Activate.ps1
python -m pip install -r .github/scripts/release-requirements.txt
```

Activate the existing environment in each new shell before running the release scripts. Run
`deactivate` when finished. The environment is under the ignored release output directory.
After dependencies are installed, the package and documentation validation itself uses only local files.
The Native AOT publish step may still need to restore NuGet dependencies.

Commit changes to the working branch before generating a local package. The packager requires the
full source commit to match checkout `HEAD`, verifies committed public file bytes, and rejects tracked
changes or uncommitted build inputs. Untracked files in `reference/` are excluded.
Use the synthetic tag `v0.0.0` and version `0.0.0` for local regression checks without creating a Git tag
or publishing a release. A genuine release uses the validated release tag and its source commit.

### Local Linux verification

From the repository root with the virtual environment active, substitute the intended tag and version
when verifying a release candidate:

```console
python .github/scripts/package-release.py \
  --tag '<tag>' \
  --source-commit "$(git rev-parse HEAD)" \
  --rid linux-x64 \
  --deployment-kind native-aot

python .github/scripts/verify-release-artifacts.py package \
  --package-results 'artifacts/release/<tag>/package-results.json' \
  --publish-executable 'artifacts/release/<tag>/publish/linux-x64/mn' \
  --rid linux-x64 \
  --deployment-kind native-aot \
  --expected-version '<version>'
```

The local Linux Native AOT run covers `linux-x64`. Native Windows packaging and execution
verification require a Windows x64 host.

### Native Windows verification

Run the following from PowerShell at the repository root with the virtual environment active:

```powershell
python .github/scripts/package-release.py `
  --tag '<tag>' `
  --source-commit (git rev-parse HEAD) `
  --rid win-x64 `
  --deployment-kind native-aot

python .github/scripts/verify-release-artifacts.py package `
  --package-results 'artifacts/release/<tag>/package-results.json' `
  --publish-executable 'artifacts/release/<tag>/publish/win-x64/mn.exe' `
  --rid win-x64 `
  --deployment-kind native-aot `
  --expected-version '<version>'
```

GitHub Actions provides the routine native Windows result. Before the initial
release is published, and after a material packaging change, repeat the manual
checks below on a real Windows installation.

## Release manifest v1

Each distribution has a `release-manifest.json` at its archive root. It describes the product
version, release tag, full source commit, RID and deployment kind, archive and executable names,
notebook and archive compatibility, CLI API versions, completion provider revision, and public
documentation entry points.

The [release manifest v1 schema](release-manifest-v1.schema.json) uses JSON Schema Draft 2020-12.
See the [valid example](examples/valid/release-manifest.json) for its shape. Consumers must first
check `format` (`memorianote.release-manifest`) and `manifestVersion` (`1`) and validate the closed
schema. Unknown contract versions and unknown fields are rejected. A structural or semantic change
to the manifest contract requires a new manifest version.

`compatibility.notebook` distinguishes the current and readable formats from migration-only input.
`compatibility.archive` identifies the format and the restore, migration and write content models.
The CLI API version is separate from the internal release-coupled completion provider revision.
The listed completion adapters are generated by the installed executable using `mn completion`.

The checked-in release compatibility descriptor supplies shared capability values and contract tests
check them against the implementation. The packager adds source and RID identity. The manifest uses
UTF-8 without BOM, LF, two-space indentation and deterministic property order. The internal
`package-results.json` records local paths, logs and hashes for release tooling and is kept outside
archives. External `SHA256SUMS` provides archive integrity; the manifest contains no archive checksum
or build-environment metadata. Neither source commit nor checksum constitutes publisher authentication.
The manifest is descriptive metadata and the executable can run independently of it.

## Verify both distributions together

After both native packages have been produced and verified from the same source revision, place the
Linux archive and Windows archive together in a directory. Verify both from the matching checkout
with the virtual environment active:

```bash
python .github/scripts/verify-release-artifacts.py distribution \
  --tag '<tag>' \
  --source-commit "$(git rev-parse HEAD)" \
  --directory '<archive-directory>'
```

The distribution check requires both manifests to agree with the source and shared compatibility and
documentation values. It checks each RID's artifact identity, safely extracts both archives, and
verifies the exact public tree and local links. Native executable smoke tests are performed separately
on their respective target systems. The draft release finalization job performs this distribution
check on the downloaded archives before uploading their checksum file.

## Archive integrity checklist

Complete these checks for both release archives:

- [ ] The tag uses `v<major>.<minor>.<patch>` and has not been moved or reused.
- [ ] The tag version, `mn --version`, archive name, archive root, and draft
      GitHub Release version agree after removing their display prefixes.
- [ ] The asset names are
      `mn-v<version>-linux-x64.tar.gz` and
      `mn-v<version>-win-x64.zip`.
- [ ] `SHA256SUMS` contains exactly one correct entry for each published
      archive.
- [ ] Each archive contains one `mn-v<version>-<rid>` root directory.
- [ ] Each root contains `LICENSE`, the application executable, and the RID-specific SQLite native
      library: `libe_sqlite3.so` on Linux or `e_sqlite3.dll` on Windows.
- [ ] Each root contains `README.md`, the complete committed `reference/` tree (including schemas,
      examples, sample notebook and image assets), and `release-manifest.json`.
- [ ] The README and public reference files match the same source commit byte for byte, and their
      relative links, images and anchors resolve offline with exact path casing.
- [ ] Both manifests validate against the bundled v1 schema, identify their respective RID and artifact,
      and agree on source commit, format and protocol compatibility, and documentation entry points.
- [ ] Each root contains the separate Native AOT debug symbol generated by publish: `mn.dbg` on
      Linux or `mn.pdb` on Windows.
- [ ] No `.dll`, `.deps.json`, `.runtimeconfig.json`, hostfxr, hostpolicy, or CoreCLR managed-runtime
      layout file is present, except for the required Windows SQLite native library.
- [ ] The Linux executable is ELF x86-64 and the Windows executable is PE x64.
- [ ] Native publish completed with no warnings and the package result records the publish log and
      empty warning inventory.
- [ ] The extracted Linux `mn` has an executable bit.
- [ ] The common package verification succeeds on native Linux and native
      Windows for the publish directory and clean archive extraction.
- [ ] No macOS, Arm, framework-dependent, managed self-contained, installer, or package-manager
      asset is attached.

## Runtime-free target check

On a clean target environment that does not have a separately installed .NET
runtime:

- [ ] Extract the archive into a new directory.
- [ ] Run `mn --version` or `mn.exe --version` and verify the release version.
- [ ] Run `--help` and the representative workspace workflow.
- [ ] Open the bundled `README.md` and follow its local links to the user guide, command reference,
      data protection, CLI API, completion, maintenance and migration documentation. Open the
      archive specification and manifest schema from the extracted documentation tree while offline.
- [ ] Run representative CLI API v1 read, write, stream, and maintenance operations and verify JSON
      or NDJSON with the published schemas.
- [ ] Check a format `2` notebook, repair it to a new output, check the output, and verify one
      copied page body.
- [ ] Confirm that no dependency is read from the repository checkout or a
      development build directory.

The target may have the .NET SDK installed only when performing the automated
runner procedure. A runtime-free manual target is required to confirm the Native AOT user
experience. Native AOT removes the separately installed .NET runtime requirement but does not
remove operating-system native library requirements.

## Install, update, and uninstall rehearsal

Keep the complete extracted directory together, including the native SQLite library, documentation,
manifest and license. Install, update and rollback use the entire versioned directory.

The user-facing procedure is maintained in the
[installation, update, and uninstall guide](../user-guide.md#installation-update-and-uninstall).
Shell completion installation and removal are maintained separately in the
[shell completion guide](../completion/README.md).

Use a disposable copy of a notebook and configuration from the previous compatible release for the
update and rollback rehearsals. Check the release notes and both releases' supported data contracts
before opening data. Retain the original installation and a verified backup, and confirm that
representative page bodies, tags, workspace selection and user configuration are readable after
the update and rollback. For compatible native archive formats, also back up using the new
release and restore to a separate notebook with the previous release. Record the tested previous
version and any compatibility differences. For format-changing releases, follow the documented
data recovery procedure using retained compatible data.

### Linux

Use a versioned application directory such as
`$HOME/.local/lib/memoria-note/<version>` and expose the executable with a
symbolic link at `$HOME/.local/bin/mn`.

- [ ] Fresh install: extract into a new versioned directory, create the link,
      start a new shell, and run `mn --version`.
- [ ] Update: install the new version beside the old one, change the link, and
      verify the new version before deleting the old directory.
- [ ] Rollback rehearsal: point the link back to the previous intact version
      without changing workspace or user data.
- [ ] Uninstall: remove the link and installed version directories without
      deleting notebooks, workspace configuration, or user configuration.

### Windows

Use a versioned directory such as
`%LOCALAPPDATA%\Programs\MemoriaNote\<version>` and add that complete directory
to the user `PATH`.

- [ ] Fresh install: expand into a new versioned directory, update the user
      `PATH`, start a new terminal, and run `mn.exe --version`.
- [ ] Update: expand the new version beside the old one, change the `PATH`
      entry, and verify the new version before deleting the old directory.
- [ ] Rollback rehearsal: restore the previous `PATH` entry without changing
      workspace or user data.
- [ ] Uninstall: remove the `PATH` entry and installed version directories
      without deleting notebooks, workspace configuration, or user
      configuration.

## zsh completion rehearsal

The supported zsh completion target is zsh 5.9 or later on the supported Linux environment.
Windows does not require zsh; PowerShell completion is verified separately on both operating
systems.

Generate completion from the installed `mn` of the same release version:

```console
mkdir -p "$HOME/.local/share/zsh/site-functions"
mn completion zsh > "$HOME/.local/share/zsh/site-functions/_mn"
```

Run `mn notebooks benchmark --workspace <local-workspace>` separately on the reference machine.
The automated artifact smoke verifies command availability and bounded test fixtures but does not
execute the full fixed benchmark workload.

Add the directory to `fpath` before `compinit` in `~/.zshrc`:

```zsh
fpath=("$HOME/.local/share/zsh/site-functions" $fpath)
autoload -Uz compinit
compinit
```

- [ ] Confirm the directory is in `fpath` before `compinit`, then start a new zsh.
- [ ] Complete the root command, a representative subcommand, `--workspace`,
      one fixed value such as `--on-conflict replace`, and representative notebook, page, Page ID,
      and tag candidates.
- [ ] Complete representative `find`, `edit`, `new`, `rename`, `delete`, `put`, `get`, and `tags`
      workflows, including tag-conditioned pages and mutation-specific tag sets.
- [ ] Confirm spaces, Unicode, quotes, dollar signs, brackets, and glob metacharacters remain data
      and do not execute shell code.
- [ ] Confirm unavailable, nonzero, malformed, timed-out, and corrupt-state providers remove only
      dynamic candidates while static options and normal command entry remain available.
- [ ] Confirm the default script passes no query-deadline override, then generate
      `mn completion zsh --query-deadline-ms 500` and confirm the provider receives the exact value
      once.
- [ ] Record the notebook benchmark raw report, completion recommendation, filesystem, and total
      elapsed time. Confirm its temporary notebook was removed.
- [ ] Regenerate `_mn` after an update and verify it came from the new binary.
- [ ] Remove `_mn` during uninstall and confirm no stale completion remains.

## PowerShell completion rehearsal

The supported PowerShell target is PowerShell 7.6 or later, launched as `pwsh`. Windows PowerShell
5.1, `powershell.exe`, PowerShell 7.5 or earlier, and a public `pwsh` generator alias are not
supported. Use the [shell completion guide](../completion/README.md#powershell-installation) for
the user-facing installation procedure.

Generate `MemoriaNote.ps1` from the installed `mn` of the same release and dot-source it from the
current-user profile. Do not pipe the generated script to `Invoke-Expression`.

- [ ] Record `$PSVersionTable.PSVersion` and confirm it is 7.6 or later.
- [ ] Confirm `mn completion powershell` writes UTF-8 without BOM, LF line endings, and no
      diagnostics, then dot-source the saved script in a new `pwsh` session.
- [ ] Complete the root command, a representative nested command, `--workspace`, one fixed value,
      and representative notebook, page, Page ID, and tag candidates.
- [ ] Complete file, directory, new-output, and application positions and confirm PowerShell-native
      candidates remain available after completer registration.
- [ ] Confirm spaces, Unicode, single quotes, double quotes, backticks, dollar signs, brackets,
      wildcard characters, and semicolons remain data and do not execute expressions.
- [ ] Confirm a function or alias named `mn` is not used as the dynamic provider when the installed
      `mn` application remains on `PATH`.
- [ ] Dot-source the same generated script twice and confirm candidate counts are not duplicated.
- [ ] Confirm unavailable, nonzero, malformed, timed-out, and corrupt-state providers remove only
      Memoria Note dynamic candidates. Distinguish PowerShell's zero-result filesystem fallback
      from provider candidates.
- [ ] Confirm the default script passes no query-deadline override, then generate
      `mn completion powershell --query-deadline-ms 500` and confirm the explicit script returns the
      same representative dynamic candidates.
- [ ] Exercise completion through PSReadLine in an interactive terminal, including completion of a
      `NewFilePathFromPageName` position and any second-Tab interaction. Automated CI uses actual
      `pwsh` with `TabExpansion2`; this item supplies the real-key interaction evidence.
- [ ] Regenerate the script after update or rollback and verify it came from the newly active
      executable.
- [ ] Remove the profile dot-source line and generated script, start a new `pwsh` session, and
      confirm no Memoria Note registration remains.

## Release evidence

Record release-specific results in the draft GitHub Release body or another
release record. The completed instance of this checklist does not need to be
committed to the repository.

```text
Tag and commit:
Draft Release URL:
Release workflow run URL:
Archive names:
Manifest version and source commit (both RIDs):
Offline document/link verification:
Distribution pair verification:
SHA256SUMS checked by:

Linux distribution and version:
Linux shell and zsh version:
Linux PowerShell version:
Linux automated smoke result:
Linux runtime-free/manual result:
Linux benchmark report and recommendation:
Linux default-deadline provider/zsh repetitions:
Linux zsh/PowerShell semantic conformance result:
Linux PowerShell TabExpansion2/PSReadLine result:

Windows edition and version:
PowerShell version:
Windows automated smoke result:
Windows runtime-free/manual result:
Windows benchmark report and recommendation:
Windows default-deadline provider repetitions:
Windows PowerShell TabExpansion2/PSReadLine result:

Install/update/uninstall result:
Previous release version and data compatibility/rollback result:
Offline documentation navigation result:
zsh regression result:
PowerShell failure fallback and removal result:
Default 200 ms decision:
Notebook check/repair result:
Page-tag workflow result:
Text-transfer default mapping result:
Legacy text-transfer mapping result:
Schema/archive compatibility result:
CLI API v1 schema/fixture result:
CLI API v1 artifact smoke result:
Known limitations or deviations:
Checked by and date:
```

Do not publish the draft Release while a native job, checksum, runtime-free
check, or required manual item is incomplete. Record an explicit deviation and
create a new patch release when a published tag or asset must be corrected.
