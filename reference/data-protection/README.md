# Memoria Note data protection and recovery

This guide covers protecting notebook data, restoring it safely, transferring text, and choosing
the appropriate recovery operation. See the [user guide](../user-guide.md) for everyday use and
[command reference](../command/README.md) for command options.

## Choose the correct operation

| Input or goal | First action and destination |
| --- | --- |
| Protect all authoritative notebook values | [Create a logical backup](#backup) with `notebooks backup` |
| Restore a native CM2 archive | [Validate and restore](#restore) to a new notebook |
| Transfer one page body or a flat text directory | [Text transfer](#text-transfer) using `put`, `get`, import, or export |
| Suspected integrity problem in a format `2` notebook | Preserve the file set and follow [Notebook check and repair](../maintenance/notebook-check-and-repair.md) |
| Format `1` notebook or CM1 archive | Preserve the original and follow [Format 1 to 2 migration](../migration/schema-v1-to-v2.md) |
| Missing or invalid selection or editor configuration | [Inspect the current state](#inspect-state-without-changing-it) |
| Legacy, unsupported, or unknown input | [Preserve the original and identify compatibility](#legacy-and-unsupported-input) |

<a name="backup"></a>

## Create and verify a backup

Archive v1/CM2 is a logical backup of all authoritative values in one format `2` notebook,
including notebook metadata, Page IDs, names, bodies, tags, timestamps, and revisions. The archive
excludes SQLite physical layout and rebuildable derived data. See the
[archive v1 specification](../archive/v1/README.md) for the format and compatibility matrix.

The backup operation reads one consistent snapshot and validates the archive before publishing
it at a new file path. Select the notebook explicitly when backing up important data:

```console
mn notebooks backup work-backup.zip --notebook work
```

The destination must not exist. Use a distinct file name for each retained backup. Store copies
independently of the live notebook, and retain earlier verified backups according to your recovery
needs. Archive checksums detect damage but do not authenticate the source.

Test that a backup is readable by running a restore dry-run with an unused target name:

```console
mn notebooks restore work-backup.zip --target backup-verification --dry-run
```

For recovery rehearsal, restore to a new notebook and check the result as described below.
A dry-run checks the archive contents; a full rehearsal also verifies that a new notebook can be
published in the target environment.

### Binary stream backup and restore

When the archive argument is omitted or exactly `-`, backup writes binary bytes to standard
output and restore reads them from standard input. Terminal-connected binary streams are rejected.
Use `./-` as an explicit path for a real file named `-`.

For example, in zsh:

```console
mn notebooks backup --notebook work > work-stream.zip
mn notebooks restore --target streamed --dry-run < work-stream.zip
mn notebooks backup --notebook work | mn notebooks restore --target copied
```

In PowerShell 7.6, use the explicit archive file argument instead of shell input redirection,
or use a native-to-native binary pipeline. Shell output redirection can truncate an existing
file before the command starts, so use a new filename or prefer the explicit backup file argument.
Check the exit status of each command in a pipeline and keep diagnostics separate from the binary
stream. See the [CLI process contract](../user-guide.md#automation-and-the-cli-process-contract).

<a name="restore"></a>

## Restore a backup

Restore accepts a native CM2 archive and creates a separate format `2` notebook. The archive is
fully validated before target creation. Existing notebooks and the input archive are preserved.
Restore never changes workspace selection.

1. Keep the original notebook and the input archive.
2. Choose an unused notebook leaf name in the target workspace.
3. Validate with `--dry-run`, then restore only if validation succeeds.

   ```console
   mn notebooks restore work-backup.zip --target restored --dry-run
   mn notebooks restore work-backup.zip --target restored
   ```

4. Verify the new file and review its contents before selecting it for everyday use.

   ```console
   mn notebooks check restored.mnote
   mn ls --notebook restored --long --show-tags
   mn notebooks metadata --notebook restored
   mn use restored
   mn status
   ```

   Run `notebooks check` with the actual file path if the workspace is elsewhere.
5. Retain the old notebook and archive until the restored data has been reviewed and backed up.
   If the result is unsuitable, explicitly select the original compatible notebook again or return
   to the workspace root with `mn use --root`.

See [restore options](../command/README.md#notebooks-restore) for syntax and
[format migration](../migration/schema-v1-to-v2.md) for CM1 input.

## Text transfer

Use `put` and `get` for one strict-UTF-8 page body, or import and export for regular files in a flat
directory. Text transfer carries text bodies and names, but does not preserve tags, Page IDs,
timestamps, revisions, or notebook metadata. A new or replaced page has the destination notebook's
identity and update semantics. Use [logical backup and restore](#backup) when those values matter.

```console
mn put README.md --notebook work --tag imported
mn get README.md exported-README.md --notebook work
mn notebooks export exported-text --notebook work
mn notebooks import imported-text --notebook work --extension .md --dry-run
```

Use existing input files and directories and new output paths. Import defaults to conflict policy
`fail`, with explicit `skip` and `replace` alternatives. Export defaults to rejecting projected-name
collisions; `--name-conflict id-suffix` can give colliding files unique names. See the
[import](../command/README.md#notebooks-import) and [export](../command/README.md#notebooks-export)
entries for exact naming, conflict, and publication behavior.

### Current and legacy name mapping

| Direction | Current default | Legacy name mapping option |
| --- | --- | --- |
| Import | Keep the selected extension in the page name | `--strip-extension` |
| Export | Preserve a portable page-name extension; otherwise add `.txt` | `--append-txt` |

For example, default import maps `README.md` selected with `--extension .md` to page
`README.md`, and default export maps that page back to `README.md`. To import a directory produced
by an exporter that appended `.txt` to the full encoded page name, use `--strip-extension` to
recover those names. To create a directory for an importer that strips the selected suffix, use
`--append-txt`.

Default export and import are intentionally not exact inverses for every name. An extensionless
page `memo` exports as `memo.txt`, which default import names `memo.txt`; `memo` and `memo.txt`
can also project to the same default output name. Inspect the conflict policy and use an archive
when exact page identity is required.

## Application update and rollback

Before updating the application, check the intended release's release notes for data compatibility,
CLI API compatibility, and completion availability. Verify the installed executable with
`mn --version`. Keep an independent compatible backup created using the working application,
and retain that application installation until the new one has opened and backed up the data
successfully.

For a format `1` source, retain the original or a CM1 archive. Migration creates a separate
format `2` notebook and has no in-place downgrade. For a current format `2` notebook, create
a native CM2 backup. Consult the [notebook format compatibility matrix](../notebook/v2/schema.md#11-format-1-and-format-2-compatibility-matrix)
and [archive compatibility](../archive/v1/README.md#8-compatibility-and-navigation) before opening
data with an older application.

Switching the installed executable does not rewrite data. When compatibility differs, recover
from the retained original or backup with a compatible application. Changes made only with the
newer format may need to be transferred separately. Preserve the newer data as well.

Follow the [installation and rollback procedure](../user-guide.md#update-and-rollback) to switch
executables, and regenerate or remove [shell completion](../completion/README.md) as appropriate for
the selected executable.

## Recovery and troubleshooting

### Inspect state without changing it

Start with these commands:

```console
mn --version
mn status
mn notebooks list --long
mn config path
mn config show
mn config validate
```

These inspection commands do not repair or replace data. Use an explicit `--workspace` or
`--notebook` override to isolate a saved-selection problem.

### Invalid workspace selection

If `mn-workspace.toml` is invalid or refers to a missing or unsupported notebook, inspect it with
`mn status`. Select a valid notebook with `mn use <notebook>` or clear the selection with
`mn use --root`. An invocation-only `--notebook` can access a valid notebook without rewriting
invalid workspace configuration.

### Invalid user configuration

Use `mn config path` to locate the file and `mn config validate` to classify it. A missing, invalid,
or unsupported `config.toml` is not silently replaced. Preserve a copy for diagnosis, then remove
or rename it only when intentionally resetting editor configuration. Run
`mn config editor setup` to create a valid replacement, or use
[invocation-only editor options](../command/README.md#editor-options) for one command.

### Notebook integrity and format problems

Stop readers and writers using the notebook before copying its source file set. Preserve the
source database and all existing SQLite sidecars together before attempting repair.
Use the [maintenance guide](../maintenance/notebook-check-and-repair.md#decide-the-next-action) to
choose check, repair, or another action for a format `2` notebook. Use the
[migration guide](../migration/schema-v1-to-v2.md) for format `1` notebooks or CM1 archives.
If the available archive is a valid CM2 input, follow the [restore procedure](#restore).

<a name="legacy-and-unsupported-input"></a>

### Legacy and unsupported archives or notebook formats

ZIP files matching a recognized pre-v1 legacy layout are explicitly rejected. Preserve the
original archive and obtain a compatible older Memoria Note release for manual recovery. Recover
or export content with that release, then create data that the current release can import,
migrate, or restore. Work from a copy rather than renaming entries or editing the legacy ZIP in
place.

An unrelated, malformed, damaged, or unsupported-version ZIP may receive a different validation
classification. A failed archive validation never creates or replaces the requested restore target.

An unknown future notebook format or archive tuple must be left unchanged until a compatible
application is available. Refer to the [notebook format specification](../notebook/v2/schema.md)
and [archive format specification](../archive/v1/README.md) to identify supported inputs.
