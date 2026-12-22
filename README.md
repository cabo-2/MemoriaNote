# Memoria Note

Memoria Note is a lightweight, database-backed command-line notepad. It stores pages in SQLite
notebook files inside a workspace and uses your preferred external editor to create and edit page
content.

The release provides Native AOT archives for 64-bit Linux and Windows. A separate .NET runtime is
not required.

## Install

Download the archive for your platform and `SHA256SUMS` from the
[latest GitHub Release](https://github.com/cabo-2/MemoriaNote/releases/latest):

- Linux x64: `mn-v<version>-linux-x64.tar.gz`
- Windows x64: `mn-v<version>-win-x64.zip`

Verify the archive against `SHA256SUMS` before extracting it. Keep the complete extracted directory
together; `mn` depends on the platform-native SQLite library beside it.

### Linux

Extract the archive into a versioned application directory and link the executable from a directory
on `PATH`. For release `v0.8.0`:

```bash
tar -xzf mn-v0.8.0-linux-x64.tar.gz
mkdir -p "$HOME/.local/lib/memoria-note" "$HOME/.local/bin"
mv mn-v0.8.0-linux-x64 "$HOME/.local/lib/memoria-note/0.8.0"
ln -s "$HOME/.local/lib/memoria-note/0.8.0/mn" "$HOME/.local/bin/mn"
mn --version
```

Ensure `$HOME/.local/bin` is on `PATH` before running `mn`.

### Windows

Extract `mn-v0.8.0-win-x64.zip` into a versioned directory such as
`%LOCALAPPDATA%\Programs\MemoriaNote\0.8.0`, add that complete directory to the user `PATH`, open a
new terminal, and run:

```powershell
mn.exe --version
```

See the [user guide](reference/user-guide.md#installation-update-and-uninstall) for checksum,
update, rollback, and uninstall instructions.

## Migrating format 1 notebooks

Memoria Note `v0.3.0` introduced notebook format `2`, which remains the current format in `v0.8.0`.
Existing format `1` notebooks must be migrated to format `2` before use. See
[Schema v1 to v2 migration](reference/migration/schema-v1-to-v2.md) for details.

## Check and repair notebooks

Memoria Note `v0.8.0` can check a format `2` notebook without changing it and can rebuild safely
readable authoritative data into a separate, fully validated notebook:

```bash
mn notebooks check work.mnote
mn notebooks repair work.mnote --output work-repaired.mnote
```

Repair never replaces the source or an existing output. See the
[notebook check and repair guide](reference/maintenance/notebook-check-and-repair.md) for issue reports,
exit status, recovery choices, and workspace selection.

## Quick start

Create a workspace and notebook, select the notebook, and configure an editor:

```bash
mkdir notes
cd notes
mn create work
mn use work
mn config editor setup
```

Create, classify, find, read, and edit a page:

```bash
mn new meeting-notes --tag project --tag active
mn ls --tag project --show-tags
mn find meeting --tag active
mn cat meeting-notes
mn edit meeting-notes
mn tags add meeting-notes --tag review
```

`mn create work` creates `work.mnote`; it does not select it automatically. The selection made by
`mn use work` is stored in the workspace's `mn-workspace.toml`. Run `mn status` at any time to see
the current workspace and notebook state.

Transfer one strict-UTF-8 text file without replacing an existing page or file:

```bash
mn put README.md --tag imported
mn get README.md exported-README.md
```

## CLI API v1

The stable, versioned JSON process API introduced in `v0.7.0` remains available in `v0.8.0`.
Each invocation performs one operation and returns a typed JSON result with a stable error code and
exit status:

```bash
mn api v1 workspace.status --workspace ./notes
printf 'API-created body\n' | mn api v1 pages.create api-note --body-stdin \
  --workspace ./notes --notebook work
mn api v1 pages.list --stream --workspace ./notes --notebook work
```

Only `pages.list` and `pages.find` support NDJSON streaming. See the
[CLI API v1 reference](reference/cli-api/v1/README.md) for all 26 operations, schemas, fixtures,
error codes, framing, and compatibility rules.

## Text import and export compatibility

`v0.6.0` introduced preservation of selected file extensions in imported page names and portable
page extensions on export. This changes the default flat-directory naming used by `v0.5.0`. Use
`--strip-extension` when importing or `--append-txt` when exporting to request the old mapping. See
the [user guide](reference/user-guide.md#backup-restore-and-data-transfer) for examples and
compatibility details.

## zsh completion

Generate completion from the installed `mn`:

```zsh
mkdir -p "$HOME/.local/share/zsh/site-functions"
mn completion zsh > "$HOME/.local/share/zsh/site-functions/_mn"
```

The generated function supports zsh 5.9 or later and combines command metadata with bounded,
read-only notebook, page, Page ID, and tag candidates. The candidate query deadline defaults to
200 ms. On slower local storage, measure the workspace and generate a script with the recommended
explicit deadline:

```bash
mn notebooks benchmark --workspace ./notes
mn completion zsh --query-deadline-ms 500 \
  > "$HOME/.local/share/zsh/site-functions/_mn"
```

The benchmark creates and removes only its own deterministic temporary notebook. It uses a fixed
workload with no automatic duration cutoff or workload reduction; press `Ctrl+C` to cancel and
request cleanup.

Add the directory to `fpath` before `compinit` in `~/.zshrc`:

```zsh
fpath=("$HOME/.local/share/zsh/site-functions" $fpath)
autoload -Uz compinit
compinit
```

Restart zsh after changing the file. Regenerate `_mn` whenever `mn` is updated so the generated
adapter and installed provider use the same protocol revision. A failed, unavailable, timed-out, or
incompatible provider silently removes only dynamic candidates; static completion and normal CLI
entry remain available. To uninstall completion, remove `_mn` and remove the `fpath` entry if the
directory is no longer used.

## Documentation

- [User guide](reference/user-guide.md): concepts, every command, operations, migration, recovery,
  troubleshooting, and the CLI process contract
- [CLI API v1](reference/cli-api/v1/README.md): versioned JSON operations, schemas, fixtures, errors,
  and compatibility policy
- [Notebook check and repair](reference/maintenance/notebook-check-and-repair.md): maintenance
  reports, safety rules, recovery choices, and exit status
- [Notebook schema v2](reference/notebook/v2/schema.md): format identity, DDL, values, validation,
  and the maintenance boundary
- [Archive v1 format](reference/archive/v1/README.md): common container and CM1/CM2 compatibility
- [Schema v1 to v2 migration](reference/migration/schema-v1-to-v2.md): upgrade, loss review, and rollback
- [Release artifact verification](reference/release/artifact-verification.md): maintainer release
  checklist

Memoria Note has stable exit-status and stream conventions for shell automation. Human-readable
diagnostic text is not a machine-readable interface; external applications should use CLI API v1.
See
[Automation and the CLI process contract](reference/user-guide.md#automation-and-the-cli-process-contract).

## Build from source

Building requires the .NET 10 SDK. From the repository root:

```bash
dotnet build MemoriaNote.sln
dotnet test MemoriaNote.sln --no-build
```

Repository builds are development builds and display a version such as
`0.8.0-dev+1a2b3c4`. Release archives display the corresponding release version without the
development suffix.

## Release limits

- Supported release artifacts are `linux-x64` and `win-x64` Native AOT archives.
- The Linux archive is built and verified on Ubuntu 24.04 and supports Ubuntu 24.04 or later on
  x64. The Windows archive supports x64 Windows versions supported by .NET 10.
- macOS, Arm, framework-dependent, managed self-contained, and ReadyToRun distributions are not
  provided.
- Installers and package-manager packages are not provided.
- Static and bounded dynamic completion are provided for zsh 5.9 or later only. Bash, fish, and
  PowerShell completion are not supported.
- Notebook files should be kept on a local filesystem. SQLite behavior on network or synchronized
  storage depends on that filesystem.

Memoria Note is licensed under the [MIT License](LICENSE).
