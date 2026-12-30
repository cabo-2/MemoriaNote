# Memoria Note user guide

This guide documents the supported Memoria Note command-line interface. Use
`mn --help` and `mn <command> --help` for concise syntax at the terminal.

- [Install, update, or uninstall](#installation-update-and-uninstall)
- [Create your first notebook and page](#quick-start)
- [Choose a workspace, notebook, or page](#target-resolution)
- [Look up a command](#command-reference)
- [Protect, transfer, or recover data](#backup-restore-and-data-transfer)
- [Inspect a notebook](#notebook-maintenance)
- [Configure shell completion](#shell-completion)
- [Automate commands](#automation-and-the-cli-process-contract)
- [Troubleshoot a problem](#recovery-and-troubleshooting)

## Name

`mn` — a lightweight command-line notepad backed by SQLite notebook files.

## Synopsis

```text
mn [--workspace <directory>] [--version] [--help]
mn <command> [arguments] [options]
mn api v1 <operation> [arguments] [options]
mn <command> --help
```

Running `mn` without a command is equivalent to `mn status`.

## Description

Memoria Note organizes data using three concepts:

- A **workspace** is one existing directory. Live `.mnote` notebook files and the optional
  `mn-workspace.toml` selection file are stored directly in that directory. Subdirectories are not
  searched for notebooks.
- A **notebook** is one SQLite `.mnote` file. A command can use the notebook selected in
  `mn-workspace.toml` or an invocation-only `--notebook` override.
- A **page** is a named text record inside a notebook. Each page has an immutable Page ID and a
  canonical set of tag labels. The Page ID can disambiguate legacy pages with duplicate names.

The current directory is the workspace unless `--workspace <directory>` is supplied. Notebook
inputs are leaf file names, not paths. The lowercase `.mnote` suffix is optional and is added when
omitted. Creating a notebook does not select it, and the CLI never selects the only notebook
implicitly.

## Installation, update, and uninstall

### Supported release artifacts

The release provides two Native AOT archives:

| Platform | Verified support target | Asset |
| --- | --- | --- |
| 64-bit Linux | Ubuntu 24.04 or later on x64 | `mn-v<version>-linux-x64.tar.gz` |
| 64-bit Windows | x64 Windows supported by .NET 10 | `mn-v<version>-win-x64.zip` |

Download the appropriate archive and `SHA256SUMS` from
[GitHub Releases](https://github.com/cabo-2/MemoriaNote/releases). A separate .NET runtime is not
required. The archive root contains the native executable, its platform-native SQLite library, and
`LICENSE`, `README.md`, the public `reference/` tree, and `release-manifest.json`; keep the
directory intact. The [release manifest schema](release/release-manifest-v1.schema.json) describes
the artifact identity and supported contract versions.

macOS, Arm, framework-dependent, managed self-contained, ReadyToRun, installer, and package-manager
distributions are not provided. The Linux Native AOT binary is built on Ubuntu 24.04; compatibility
with older Linux versions or other distributions is not part of the release support contract.

### Verify a download

On Linux, place the archive and `SHA256SUMS` in the same directory and run:

```bash
sha256sum --ignore-missing --check SHA256SUMS
```

Confirm that exactly the downloaded release archive reports `OK` and that its file name contains
the expected tag and RID.

On Windows, substitute the downloaded version in these commands, then compare the archive digest
with the matching line in `SHA256SUMS`:

```powershell
Get-FileHash .\mn-v<version>-win-x64.zip -Algorithm SHA256
Select-String "mn-v<version>-win-x64.zip" .\SHA256SUMS
```

The hexadecimal values must be equal, ignoring letter case.

### Linux installation

Install each release beside earlier versions and expose it through a symbolic link. Replace
`<version>` with the downloaded release number in the examples.

```bash
version='<version>'
tar -xzf "mn-v${version}-linux-x64.tar.gz"
mkdir -p "$HOME/.local/lib/memoria-note" "$HOME/.local/bin"
mv "mn-v${version}-linux-x64" "$HOME/.local/lib/memoria-note/$version"
ln -s "$HOME/.local/lib/memoria-note/$version/mn" "$HOME/.local/bin/mn"
mn --version
```

Add `$HOME/.local/bin` to `PATH` if the login environment does not already include it. Do not copy
only the `mn` executable out of its installed directory because the SQLite library must remain
beside it.

### Windows installation

Extract the ZIP, then move or rename its complete root directory to a versioned location such as:

```text
%LOCALAPPDATA%\Programs\MemoriaNote\<version>
```

Add that version directory—not just `mn.exe`—to the user `PATH`. Open a new terminal and verify the
installed version:

```powershell
mn.exe --version
```

### Update and rollback

Verify and install a new version beside the old version before switching to it.

- On Linux, replace `$HOME/.local/bin/mn` with a symbolic link to the new version only after the new
  executable passes `mn --version`.
- On Windows, replace the old Memoria Note directory in the user `PATH` with the new version
  directory, then open a new terminal and verify it.
- Regenerate every installed shell completion adapter after switching the executable. See
  [Shell completion](completion/README.md).

For an application rollback, point the Linux link or Windows `PATH` entry back to the previous
intact version. Installing, updating, rolling back, or removing the application does not alter
workspaces, notebook files, workspace selection, or user configuration.

Before switching to another release, read its release notes and review the
[data compatibility and backup guidance](data-protection/README.md#application-update-and-rollback).
Keep the earlier installation and a compatible backup until the new installation has been verified.
When the downloaded package includes `release-manifest.json`, consult it for artifact identity
and supported contract versions.

### Uninstall

Remove the Linux symbolic link or the Windows user `PATH` entry, then remove the installed version
directories. Remove installed shell completion using the
[shell-specific procedure](completion/README.md). Do not delete
`.mnote` files, `mn-workspace.toml`, or the application-data directory unless the associated user
data is intentionally being removed.

## Quick start

Create a workspace and notebook, select it, and configure an editor:

```bash
mkdir notes
cd notes
mn create work
mn use work
mn config editor setup
```

Create and use a page:

```bash
mn new meeting-notes --tag project --tag active
mn ls --tag project --show-tags
mn find meeting --tag active
mn cat meeting-notes
mn edit meeting-notes
mn tags add meeting-notes --tag review
mn rename meeting-notes project-notes
```

Preview a deletion and confirm interactively:

```bash
mn delete project-notes --dry-run
mn delete project-notes
```

For an intentional non-interactive deletion, use `--force` instead of the interactive command.

Return to the virtual workspace root without deleting anything:

```bash
mn use --root
```

## Target resolution

### Workspace selection

Workspace-aware commands use the process current directory by default. The inherited
`--workspace <directory>` option selects a different existing directory for that invocation only:

```bash
mn --workspace /path/to/notes status
mn --workspace /path/to/notes ls --notebook work
```

The `config` and `completion` command groups do not use a workspace.

### Notebook selection

Commands that operate on one notebook resolve their target in this order:

1. `--notebook <notebook>` for that invocation;
2. the selection stored by `mn use <notebook>`;
3. no target, which is reported instead of selecting a notebook implicitly.

An invocation override does not read, repair, or change `mn-workspace.toml`. A missing, invalid, or
unsupported saved notebook is reported without falling back to another notebook. `mn use --root`
removes the saved selection; it does not remove notebook files.

Notebook file symbolic links are supported and their workspace leaf name is stored. The
`mn-workspace.toml` file itself must not be a symbolic link. Local filesystems are recommended
because SQLite locking and synchronized writes depend on filesystem behavior.

### Page selection

`edit`, `cat`, `rename`, `delete`, and page-specific `tags` commands select a page by exact name or
by `--id`, but never both. `get` deliberately accepts an exact page name only. A Page ID can be a
complete UUID or a prefix of 4 to 32 hexadecimal characters:

```bash
mn cat --id 744ffba0-0000-0000-0000-000000000000
mn edit --id 744f
```

The prefix must match exactly one page. Use `mn ls --long` or `mn find` to obtain Page IDs and
select a page with `--id`. Rename keeps the Page ID unchanged.

`cat`, `edit`, `rename`, `delete`, and `get` accept repeatable `--tag <tag-pattern>` or
`--untagged` as a precondition on the already exact target. These options never select a different
page. Every supplied tag pattern must match at least one current label; `--untagged` instead
requires the target to have no labels. A mismatch returns conflict status without writing the body
to standard output, opening an editor, prompting, mutating the page, or publishing a file.

Literal tag labels contain 1 through 64 Unicode scalar values, have no leading or trailing
whitespace, and contain no control characters or invalid Unicode. Labels are compared ordinally;
case and Unicode normalization differences remain distinct. Tag patterns use the same Memoria Note
glob syntax as page-name patterns and match complete labels case-sensitively. Canonical tag sets
remove ordinal duplicates and use stable UTF-8 byte ordering.

## Everyday workflows

Use a selected notebook for everyday commands, or specify `--notebook` for one invocation.
For example, search for project pages and inspect matching content:

```bash
mn ls 'project-*' --show-tags
mn find release --tag active
mn cat --id 744f
```

Replace the example Page ID prefix with one from your results.

To transfer an existing UTF-8 file, select a notebook, then create a page and write its body to a
new file:

```bash
mn use work
mn put README.md --tag imported
mn get README.md exported-README.md --tag imported
```

See [Text transfer](data-protection/README.md#text-transfer) for bulk import and export.

## Command reference

Use `mn <command> --help` for current syntax. The
[command reference](command/README.md) explains each command, its options, and effects.

- <a name="global-options"></a>[Global options](command/README.md#global-options) — workspace override, version, and help.

### Workspace and notebook selection

- <a name="create"></a>[`create`](command/README.md#create) — Create a notebook.
- <a name="use"></a>[`use`](command/README.md#use) — Select a notebook.
- <a name="status"></a>[`status`](command/README.md#status) — Inspect workspace status.

### Notebook operations

- <a name="notebooks-list"></a>[`notebooks list`](command/README.md#notebooks-list) — List notebooks.
- <a name="notebooks-benchmark"></a>[`notebooks benchmark`](command/README.md#notebooks-benchmark) — Measure notebook performance.
- <a name="notebooks-check"></a>[`notebooks check`](command/README.md#notebooks-check) — Check a notebook.
- <a name="notebooks-repair"></a>[`notebooks repair`](command/README.md#notebooks-repair) — Repair a notebook.
- <a name="notebooks-backup"></a>[`notebooks backup`](command/README.md#notebooks-backup) — Back up a notebook.
- <a name="notebooks-restore"></a>[`notebooks restore`](command/README.md#notebooks-restore) — Restore an archive.
- <a name="notebooks-migrate"></a>[`notebooks migrate`](command/README.md#notebooks-migrate) — Migrate an older notebook.
- <a name="notebooks-import"></a>[`notebooks import`](command/README.md#notebooks-import) — Import a text directory.
- <a name="notebooks-export"></a>[`notebooks export`](command/README.md#notebooks-export) — Export a text directory.
- <a name="notebooks-metadata"></a>[`notebooks metadata`](command/README.md#notebooks-metadata) — Inspect or update notebook metadata.

### Page operations

- <a name="new"></a>[`new`](command/README.md#new) — Create a page with an editor.
- <a name="put"></a>[`put`](command/README.md#put) — Create a page from a file.
- <a name="get"></a>[`get`](command/README.md#get) — Write a page to a file.
- <a name="edit"></a>[`edit`](command/README.md#edit) — Edit a page.
- <a name="ls"></a>[`ls`](command/README.md#ls) — List pages.
- <a name="find"></a>[`find`](command/README.md#find) — Search page bodies.
- <a name="cat"></a>[`cat`](command/README.md#cat) — Print a page body.
- <a name="rename"></a>[`rename`](command/README.md#rename) — Rename a page.
- <a name="delete"></a>[`delete`](command/README.md#delete) — Delete a page.

### Tag operations

- <a name="tags"></a>[`tags`](command/README.md#tags) — List and modify page tags.

### User configuration

- <a name="config"></a>[`config`](command/README.md#config) — Inspect and configure the editor.

### Completion generators

- <a name="completion-zsh"></a>[`completion zsh`](command/README.md#completion-zsh) — Generate zsh completion.
- <a name="completion-powershell"></a>[`completion powershell`](command/README.md#completion-powershell) — Generate PowerShell completion.

For versioned automation, see [CLI API v1](cli-api/v1/README.md).

## External editor and user configuration

Run the interactive setup:

```bash
mn config editor setup
```

The workflow offers three selections. Choose a usable editor to complete the quick start:

1. **Environment variable** — enter a variable name, or press Enter for `EDITOR`. The variable's
   current value is resolved each time an editor is started.
2. **Program** — enter an executable and its arguments as separate values. They are not parsed as a
   shell command.
3. **Unset** — explicitly leave the editor unconfigured.

Memoria Note waits for the editor to exit successfully before committing changed content.
For invocation-only editor overrides, arguments, failure behavior, and configuration inspection,
see [Editor options](command/README.md#editor-options).

## Notebook maintenance

For a format `2` notebook that may be damaged, preserve the source file set and run a read-only
check on its file path:

```console
mn notebooks check "work.mnote"
```

See [Notebook check and repair](maintenance/notebook-check-and-repair.md) for interpreting the
report and repairing safely readable data to a new file. Format `1` inputs require the
[format migration workflow](migration/schema-v1-to-v2.md).

## Backup, restore, and data transfer

Create a logical archive when you need a full-fidelity backup of notebook content. Use text
transfer for page bodies and projected names. Before restoring, validate the archive and choose
a new notebook name.

See [Data protection and recovery](data-protection/README.md) for choosing an operation,
creating and verifying backups, restoring, and transferring text.

## Shell completion

Memoria Note supports zsh 5.9 or later and PowerShell 7.6 or later. Generated adapters combine
static command metadata, shell-native path completion, and bounded read-only notebook, page, Page
ID, and tag candidates. New notebook, page, and tag values remain free input where commands create
them, and candidate selection never replaces normal command validation.

See [Shell completion](completion/README.md) for the support matrix, installation, deadline tuning,
update, rollback, removal, candidate behavior, failure fallback, and troubleshooting.

## Automation and the CLI process contract

This section is the documentation source of truth for the release's process-level
automation contract.

### Exit status

| Status | Classification | Meaning |
| ---: | --- | --- |
| `0` | success | Operation completed, produced no changes, or was declined by the user |
| `1` | unexpected | Unexpected internal failure |
| `2` | validation | Invalid syntax, option, input, data, or unsupported format |
| `3` | not found | Required file, directory, notebook, page, or configuration was not found |
| `4` | conflict | Existing or ambiguous data prevents the requested operation |
| `5` | storage | Filesystem, database, archive, editor, or other external I/O failure |
| `6` | partial | A validated migration or streamed listing/search result is incomplete |
| `130` | canceled | Process cancellation such as `Ctrl+C` |

A non-affirmative answer to the delete prompt and a canceled config setup are user decisions, not
process cancellation; they return `0` and make no change. `Ctrl+C` returns `130` when cancellation
is observed by the command.

### Standard streams

- Help, version, successful human-readable output, summaries, and read-only reports use standard
  output.
- Expected diagnostics use standard error with an `Error:` prefix.
- Cancellation caused by process interruption uses standard error with a `Canceled:` prefix.
- Unexpected failures use standard error with a `Fatal:` prefix. Internal exception details are
  not part of normal terminal output.
- `mn cat` writes only the page body to standard output.
- `mn get` writes the page body only to its destination file and writes a human summary to standard
  output.
- `notebooks backup` writes only binary archive bytes when standard output is selected.
- `notebooks restore` can read binary archive bytes from standard input.
- `notebooks metadata <text-option> -` reads the value from standard input.
- `mn completion zsh` and `mn completion powershell` write only the requested completion script to
  standard output.
- A recognized `mn api v1` operation writes its JSON or NDJSON response to standard output,
  including expected failures. Standard error is reserved for failures outside that recognized API
  boundary or when a response cannot be published.

Do not merge standard error into a raw output stream that will be stored or piped as page,
archive, or completion content.

### State-reporting output

`mn status` writes the complete state report to standard output even when a missing selection
returns `3`, or invalid/unsupported state returns `2`. It does not duplicate the already reported
detail on standard error. `mn config show` and `mn config validate` may likewise write a status such
as `invalid`, `unsupported`, or `missing` to standard output before returning the classified
failure and diagnostic.

A completed `notebooks check` issue report and a completed `notebooks repair` refusal report also
remain on standard output while returning `2`. Fatal maintenance errors that prevent a complete
report use standard error instead.

Scripts must check the exit status as well as consuming state-reporting output.

### Stability boundary

Exit-status classifications, stream placement, and outputs explicitly documented as raw are the
human-command automation contract. Human-readable help, notifications, diagnostic sentences,
tables, labels, and whitespace must not be parsed as an external application API.

External applications that require typed, versioned results should use `mn api v1`. It provides 26
notebook, page, tag, transfer, archive, migration, and maintenance operations as single JSON
documents, with optional NDJSON streaming for `pages.list` and `pages.find`. It does not provide a
batch protocol, persistent process, or REST API. The [CLI API v1 reference](cli-api/v1/README.md)
defines operation syntax, response schemas, fixtures, stable error codes, and compatibility rules.

### Non-interactive commands

- Use `delete --force` when deletion is intentional and no terminal prompt is available; use
  `--dry-run` first when validation and target reporting are needed.
- `config editor setup` is interactive. Use per-invocation `--editor` options for non-interactive
  execution rather than scripting its prompts.
- Redirect binary backup and restore streams; terminal-connected binary streams are rejected.
- `put`, `get`, import, and export use explicit filesystem paths and never prompt for overwrite.
- Quote workspace, notebook, page, and path arguments according to the calling shell.

## Recovery and troubleshooting

Start with `mn status`, `mn notebooks list --long`, and `mn config validate` to identify problems
without altering data. Follow the appropriate recovery procedure:

- <a name="inspect-state-without-changing-it"></a>[Inspect state](data-protection/README.md#inspect-state-without-changing-it).
- <a name="invalid-workspace-selection"></a>[Resolve a workspace selection problem](data-protection/README.md#invalid-workspace-selection).
- <a name="invalid-user-configuration"></a>[Resolve a user configuration problem](data-protection/README.md#invalid-user-configuration).
- <a name="restore-and-rollback"></a>[Restore a backup](data-protection/README.md#restore) or
  [review rollback compatibility](data-protection/README.md#application-update-and-rollback).
- <a name="legacy-archives"></a>[Handle legacy archives and unsupported input](data-protection/README.md#legacy-and-unsupported-input).

## Files

| File or directory | Purpose |
| --- | --- |
| `<workspace>/*.mnote` | Live SQLite notebooks directly beneath the workspace |
| `<workspace>/mn-workspace.toml` | Versioned saved notebook selection |
| Path printed by `mn config path` | Versioned user editor configuration (`config.toml`) |
| `$HOME/.local/share/zsh/site-functions/_mn` | Recommended user zsh completion file |
| User-owned `MemoriaNote.ps1` referenced by the PowerShell profile | Recommended PowerShell completion file |

Use `mn config path` to discover the exact `config.toml` path on the current platform. Temporary
editor documents, logs, and other runtime files are application implementation details and should
not be used as durable data.

## Environment

| Variable | Behavior |
| --- | --- |
| `EDITOR` | Default editor variable name offered by interactive setup |
| User-selected editor variable | Read when starting the editor if environment selection is configured |
| `MEMORIA_NOTE_APPLICATION_DATA_DIRECTORY` | Overrides the application-data directory for this process |
| `PATH` | Locates `mn` and editor executables when a path is not explicit |
| `HOME` | Used by documented installation and shell completion paths |

The application-data override is useful for isolated execution and testing. Pointing it at another
directory changes which `config.toml` the process uses; it does not change the workspace.

## Limitations

- Release support is limited to the `linux-x64` and `win-x64` Native AOT archives.
- Notebooks should be kept on a local filesystem; network and synchronized filesystem behavior is
  outside the support contract.
- Workspaces are flat. Notebook discovery does not recurse into subdirectories.
- Text import and export are flat and do not carry tags or full page identity metadata.
- Static and bounded dynamic completion are supported for zsh 5.9 or later and PowerShell 7.6 or
  later. Bash, fish, Windows PowerShell 5.1, and PowerShell 7.5 or earlier are not supported.
- There is no installer, automatic updater, package-manager package, or automatic data migration.
- CLI API v1 performs one operation per process; there is no batch, persistent-process, or REST
  interface.
- Archive v1 checksums detect damage but are not signatures and do not prove provenance.

For maintainer checks performed before publishing a release, see the
[release artifact verification checklist](release/artifact-verification.md).
