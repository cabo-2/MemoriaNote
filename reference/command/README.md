# Memoria Note command reference

Use this reference to look up human CLI command syntax, options, target selection, and effects.
Start with the [user guide](../user-guide.md) for installation and everyday workflows. The
[CLI API v1 reference](../cli-api/v1/README.md) describes versioned machine-readable operations.

## Invocation and global options

All command groups and leaf commands accept `--help`. Help is written to standard output and
returns exit status `0` without initializing workspace, notebook, or user-configuration state.
Invoking `mn notebooks`, `mn tags`, `mn config`, `mn config editor`, `mn completion`,
`mn api`, or `mn api v1` without a leaf command shows that group's help and returns `0`.
Running `mn` without a command is equivalent to `mn status`.

<a name="global-options"></a>

| Option | Behavior |
| --- | --- |
| `--workspace <directory>` | Use an existing directory as the workspace for this invocation |
| `--version` | Write `mn <informational-version>` and exit without runtime-state access |
| `--help` | Show root help |

`--workspace` is inherited by workspace-aware subcommands and may be placed before or after the
subcommand.

See [Target resolution](../user-guide.md#target-resolution) for shared workspace, notebook, and page
selection rules, and the [CLI process contract](../user-guide.md#automation-and-the-cli-process-contract)
for exit statuses and standard streams.

## Workspace and notebook selection

<a name="create"></a>

### Create a notebook (`create`)

```text
mn create <notebook> [--workspace <directory>]
```

Creates a format `2` notebook directly in the workspace. The `.mnote` suffix is optional. The
command does not overwrite an existing file or directory and does not select the new notebook.
For example, `mn create work` creates `work.mnote`.

<a name="use"></a>

### Select a notebook (`use`)

```text
mn use <notebook> [--workspace <directory>]
mn use --root [--workspace <directory>]
```

Validates and saves one notebook selection, or returns to the virtual workspace root. Exactly one
of `<notebook>` and `--root` is required. Selection is updated atomically. For example, run `mn use work` to select the notebook
and `mn use --root` to clear the selection.

<a name="status"></a>

### Inspect workspace status (`status`)

```text
mn status [--workspace <directory>]
```

Shows the physical workspace, virtual location, selected notebook, and one of `root`, `ready`,
`read-only`, `missing`, `invalid`, or `unsupported`. It may include a detail and safe next action.
`root`, `ready`, and `read-only` return success. See
[State-reporting output](../user-guide.md#state-reporting-output) for nonzero cases.

## Notebook operations

<a name="notebooks-list"></a>

### List notebooks (`notebooks list`)

```text
mn notebooks list [-l|--long] [--workspace <directory>]
```

Lists validly named lowercase `.mnote` entries directly beneath the workspace in ordinal file-name
order. `--long` includes current-selection, validation, file-type, and format columns. Listing is
read-only; exceptional entries remain visible and do not make an otherwise completed listing fail. Use `mn notebooks list --long` to inspect invalid or unsupported
entries as well as the current selection.

<a name="notebooks-benchmark"></a>

### Measure notebook performance (`notebooks benchmark`)

```text
mn notebooks benchmark [--workspace <directory>]
```

Measures sequential and deterministic random notebook storage operations, followed by the same
read-only page-name, Page ID, and tag candidate queries used by dynamic completion. It reports
first-sample and percentile latency and recommends one of the supported completion query deadlines.

The command creates a uniquely named `mn-benchmark-*.mnote` notebook in the effective workspace.
It does not read or change existing notebooks, workspace selection, or user configuration. The
fixed `notebook-benchmark-v1` workload contains 1,024 pages with 4,096-byte bodies, 256 point
updates, and 512 point reads. It is not automatically shortened and has no elapsed-time cutoff.
Progress is written to standard error and the final report to standard output. Press `Ctrl+C` to
cancel; completed, failed, and canceled runs all attempt to remove the exact temporary SQLite file
set owned by the run. If cleanup fails, the residual path is reported.

The recommendation is derived only from valid completion-query samples. It applies a two-times
safety margin to the largest first sample or measured p95 and selects 200, 300, 500, 1,000, 2,000,
or 5,000 ms. Storage throughput is diagnostic context and is not used to infer the deadline. The
command does not modify an installed completion script or provide a versioned machine-readable
result. See [Query deadline](../completion/README.md#query-deadline) for applying the recommendation.

<a name="notebooks-check"></a>

### Check a notebook (`notebooks check`)

```text
mn notebooks check <source>
```

Checks an existing format `2` notebook at a file path resolved from the process current directory.
The command reports issues without modifying the source or its sidecars. See
[Notebook check and repair](../maintenance/notebook-check-and-repair.md#check-a-notebook)
for validation layers, issue codes, and report interpretation.

<a name="notebooks-repair"></a>

### Repair a notebook (`notebooks repair`)

```text
mn notebooks repair <source> --output <notebook>
```

Reconstructs safely readable authoritative format `2` data in a separate, validated notebook.
Both arguments are paths relative to the process current directory. The output must be new.
See [Notebook check and repair](../maintenance/notebook-check-and-repair.md#repair-a-notebook)
for preflight, refusal conditions, and publication safety.

<a name="notebooks-backup"></a>

### Back up a notebook (`notebooks backup`)

```text
mn notebooks backup [<archive>] [--notebook <notebook>] [--workspace <directory>]
```

Creates a validated archive v1/CM2 backup from one consistent format `2` notebook snapshot.
An explicit file destination must be new. Omit `<archive>` or use `-` to write binary archive bytes
to redirected standard output; use `./-` for a literal file named `-`.

See [Create and verify a backup](../data-protection/README.md#backup) for examples and safe storage.

<a name="notebooks-restore"></a>

### Restore an archive (`notebooks restore`)

```text
mn notebooks restore [<archive>] --target <notebook> [--dry-run]
```

Restores a validated archive v1/CM2 into a new format `2` notebook in the workspace.
`--dry-run` validates the archive and reports counts without creating the target. Omit
`<archive>` or use `-` to read redirected binary standard input. Restore never selects the output.

See [Restore a backup](../data-protection/README.md#restore) for validation and selection steps.

<a name="notebooks-migrate"></a>

### Migrate an older notebook (`notebooks migrate`)

```text
mn notebooks migrate <source> --output <notebook>
    [--resolution <file>] [--dry-run]
    [--report-level error|warning|info]
```

Migrates a live format `1` notebook or CM1 archive into a separate format `2` notebook. The source,
existing destinations, and workspace selection are never modified. `--output` is required for a
dry-run as well as publication. The default report level is `warning`; page-local errors may
produce a fully validated partial output and exit status `6`.

Read the [schema v1 to v2 migration guide](../migration/schema-v1-to-v2.md) before migrating. It
documents backup, loss and warning policy, the resolution document, reruns, workspace selection,
and rollback.

<a name="notebooks-import"></a>

### Import a text directory (`notebooks import`)

```text
mn notebooks import <directory> [--notebook <notebook>]
    [--extension <extension>]... [--strip-extension]
    [--on-conflict fail|skip|replace] [--dry-run]
```

Imports regular files directly beneath one flat directory. The default selection is lowercase
`.txt`; one or more `--extension` options replace that selection with the specified literal,
ordinal suffixes. Overlapping suffixes use the longest match. Subdirectories and non-regular
entries are ignored, and every selected file must contain strict UTF-8 text.

By default, the selected extension remains part of the exact page name: `README.txt` becomes
`README.txt`, and `guide.md` selected with `--extension .md` becomes `guide.md`.
`--strip-extension` removes the selected suffix after file-name decoding, using the legacy name mapping. The default conflict policy is `fail`:

| Policy | Existing page name |
| --- | --- |
| `fail` | Reject the complete import |
| `skip` | Keep the existing page and count it as skipped |
| `replace` | Replace exactly one matching existing page; reject ambiguous legacy duplicates |

`--dry-run` validates and reports the planned counts without changing the notebook. Import is
atomic: validation or write failure does not leave a partial import. A logically read-only notebook
rejects imports.

See [Text transfer](../data-protection/README.md#text-transfer) for mapping examples and data loss boundaries.

<a name="notebooks-export"></a>

### Export a text directory (`notebooks export`)

```text
mn notebooks export <directory> [--notebook <notebook>]
    [--append-txt]
    [--name-conflict fail|id-suffix]
```

Exports pages as a new flat directory of BOM-free UTF-8 files. A portable extension already in the
page name is preserved, so `README.md` exports as `README.md`; an extensionless name such as `memo`
exports as `memo.txt`. `--append-txt` instead encodes the complete page name and appends `.txt`,
using the legacy name mapping.

The destination path must not already exist. The default `fail` policy rejects projected output
name collisions; `id-suffix` adds Page ID material to produce unique physical names. Export does
not change the notebook. Text export carries bodies and projected names only, not tags, Page IDs,
timestamps, revisions, or notebook metadata.

See [Text transfer](../data-protection/README.md#text-transfer) for mapping examples and data loss boundaries.

<a name="notebooks-metadata"></a>

### Inspect or update notebook metadata (`notebooks metadata`)

```text
mn notebooks metadata [--notebook <notebook>]
mn notebooks metadata [--notebook <notebook>] <one-update-option>
```

With no update option, displays notebook metadata. Specify at most one of:

| Option | Value |
| --- | --- |
| `--title <value>` | Display title |
| `--description <value>` | Description |
| `--author <value>` | Author |
| `--tag <value>` | Tag |
| `--read-only true|false` | Logical page-write protection |

For text fields, an exact value of `-` reads strict text input from a pipe or redirected standard
input. It is rejected when standard input is interactive. Logical read-only protection prevents
page-changing commands; setting it back to `false` remains available.
For example, `mn notebooks metadata --title "Project notes"` sets the display title.

## Page operations

<a name="new"></a>

### Create a page with an editor (`new`)

```text
mn new <page-name> [--notebook <notebook>]
    [--tag <label>]...
    [--editor <executable> [--editor-arg <argument>]...]
```

Opens an external editor and creates the page only after the editor exits successfully and the
content passes validation. A duplicate current page name is rejected. If the editor makes no
change, no page is created. Each `--tag` value is a literal initial label, not a pattern. Duplicate
labels are removed and the canonical set is stored atomically with the new page. See [editor options](#editor-options)
for editor overrides, and the [quick start](../user-guide.md#quick-start) for an example.

<a name="put"></a>

### Create a page from a file (`put`)

```text
mn put <file> [--name <page-name>] [--tag <label>]...
    [--notebook <notebook>]
```

Creates one page from one existing regular strict-UTF-8 text file. The default exact page name is
the complete input leaf name, including its extension; `--name` completely replaces that default.
Repeatable `--tag` values are literal initial labels with the same semantics as `new --tag`.

`put` does not open an editor, replace an existing page, delete or rename the source, or infer a
content type from the extension. File validation and page creation either complete together or
leave no page. Success writes a human-readable summary to standard output.

<a name="get"></a>

### Write a page to a file (`get`)

```text
mn get <page-name> <file> [--tag <tag-pattern>]... [--untagged]
    [--notebook <notebook>]
```

Publishes one exact page body as a new BOM-free UTF-8 file. The output path is explicit and is not
inferred from the page name. The destination parent must already exist, and an existing file,
directory, symbolic link, or other filesystem entry is never replaced. `get` accepts exact page
name selection only; it does not accept `--id`.

Repeatable `--tag` patterns are combined with AND and `--untagged` is mutually exclusive with
them. The body and tag precondition come from one current snapshot. A mismatch or publication
failure leaves the final destination absent. Success writes a summary to standard output, never
the page body. See [Text transfer](../data-protection/README.md#text-transfer) for examples of
`put` and `get`.

<a name="edit"></a>

### Edit a page (`edit`)

```text
mn edit <page-name> [--tag <tag-pattern>]... [--untagged]
    [--notebook <notebook>]
    [--editor <executable> [--editor-arg <argument>]...]
mn edit --id <uuid-or-prefix> [--tag <tag-pattern>]... [--untagged]
    [--notebook <notebook>]
    [--editor <executable> [--editor-arg <argument>]...]
```

Opens the selected page in an external editor. The update is committed only when the editor exits
successfully, returns valid content, and the stored page has not changed since editing began. No
change is written when the editor content is unchanged. Tag options are target preconditions and
do not edit the tag set. See [editor options](#editor-options) for invocation-only overrides.

<a name="ls"></a>

### List pages (`ls`)

```text
mn ls [<page-name-pattern>] [--notebook <notebook>]
    [--tag <tag-pattern>]... [--untagged] [--show-tags]
    [--sort name|updated|created] [-r|--reverse]
    [--limit <positive-count>] [-l|--long]
```

Lists pages or matches complete page names with a case-sensitive Memoria Note glob. The default
sort is `name`; `updated` and `created` use stable name and Page ID tie-breaks, and `--reverse` reverses the
complete selected order. `--limit` returns at most the requested positive number. `--long` includes
all page metadata columns and the complete Page ID. Listing is read-only.

Repeatable `--tag` patterns are combined with AND. `--untagged` is mutually exclusive with
`--tag` and matches pages whose canonical tag set is empty. Name and tag filters are applied before
sorting and limiting. Existing short and long layouts do not show tags unless `--show-tags` is
specified; that option appends the canonical authoritative tag set.

Glob metacharacters are `*`, `?`, character classes such as `[A-Z]`, negated classes `[!0-9]` or
`[^0-9]`, and backslash escape. Matching is ordinal, case-sensitive, and does not normalize
Unicode. Quote wildcard patterns so the shell passes one unchanged argument:

```bash
mn ls 'project-*'
mn ls "project-*"
mn ls 'literal\*name'
```

In zsh, an unquoted wildcard with no filesystem match is rejected by the default `NOMATCH` behavior
before `mn` starts. In bash, an unquoted wildcard that does match filesystem entries is expanded
before `mn` starts. Quoting is therefore recommended in every shell. In zsh, `mn ls project\*`
passes `project*`, while `mn ls "project\*"` preserves the backslash and asks Memoria Note to match
a literal `*`. `noglob mn ls project*` is an occasional zsh alternative; changing shell-wide
`NOMATCH` behavior is not recommended.

If output has already begun when storage or cancellation fails, `ls` reports the number of pages
already printed, identifies the output as incomplete, and exits with status `6`.

<a name="find"></a>

### Search page bodies (`find`)

```text
mn find <keyword>... [--notebook <notebook>]
    [--name <page-name-pattern>]
    [--tag <tag-pattern>]... [--untagged]
    [--sort name|updated] [--limit <count>]
    [--case-sensitive] [--no-snippet]
```

Finds pages whose bodies contain every literal keyword. Keywords are split on Unicode whitespace
and combined with AND. Text such as `AND`, `OR`, `*`, and quotes remains literal; shell quoting does
not create a phrase. One- and two-scalar keywords are accepted. The default uses culture-independent
ordinal case-insensitive comparison; `--case-sensitive` uses ordinal case-sensitive comparison.
Neither mode applies Unicode normalization, diacritic removal, width or kana conversion, or word
boundaries.

`--name` adds a complete page-name glob. Repeatable `--tag` patterns add AND conditions, while
`--untagged` requires an empty tag set and cannot be combined with `--tag`. Body keywords, name,
and every tag condition are all combined with AND before sorting and limiting.

The default sort is `name`, the default limit is `20`, and the maximum is `1000`. A result contains
the complete Page ID and escaped page name on its first line. Unless `--no-snippet` is used, the
second line contains a sanitized body window with matches marked by ASCII `[[` and `]]`:

```text
744ffba0-0000-0000-0000-000000000000 meeting-notes
  discuss [[release]] readiness
```

Use the Page ID directly, avoiding ambiguity and shell interpretation of the name:

```bash
mn cat --id 744ffba0-0000-0000-0000-000000000000
mn edit --id 744ffba0-0000-0000-0000-000000000000
```

Zero results are a successful invocation with no output. `find` searches page bodies; `ls` matches
page names. Neither command searches multiple notebooks. A format `1` notebook produces migration
guidance; an unknown newer format is rejected without assuming it can be migrated. Invalid queries
return status `2`, storage or timeout before output returns `5`, and process cancellation returns
`130`. A failure after one or more results reports incomplete output and returns `6`.

<a name="cat"></a>

### Print a page body (`cat`)

```text
mn cat <page-name> [--tag <tag-pattern>]... [--untagged]
    [--notebook <notebook>]
mn cat --id <uuid-or-prefix> [--tag <tag-pattern>]... [--untagged]
    [--notebook <notebook>]
```

Writes exactly one page body to standard output. It does not add a heading or success message,
which makes it suitable for redirection and pipelines. Diagnostics remain on standard error. Tag
options are target preconditions and are never included in the body output.

<a name="rename"></a>

### Rename a page (`rename`)

```text
mn rename <page-name> <new-name> [--tag <tag-pattern>]... [--untagged]
    [--notebook <notebook>]
mn rename --id <uuid-or-prefix> <new-name> [--tag <tag-pattern>]... [--untagged]
    [--notebook <notebook>]
```

Renames one page without changing its Page ID or body. A current page with the replacement name is
a conflict. `--id` is the safe form for legacy duplicate names. Tag options are target
preconditions and do not change the tag set. For example, `mn rename meeting-notes project-notes`
changes the name of one page.

<a name="delete"></a>

### Delete a page (`delete`)

```text
mn delete <page-name> [--tag <tag-pattern>]... [--untagged]
    [--notebook <notebook>] [--dry-run] [--force]
mn delete --id <uuid-or-prefix> [--tag <tag-pattern>]... [--untagged]
    [--notebook <notebook>] [--dry-run] [--force]
```

`--dry-run` validates and identifies the fixed Page ID without prompting or deleting. Without
`--dry-run` or `--force`, deletion prompts on standard error only when standard input and the prompt
stream are both interactive. Only `y` or `yes`, ignoring case and surrounding whitespace, confirms.
Every other answer, an empty line, or EOF is a successful user cancellation and changes nothing.

Non-interactive deletion requires `--force`. It skips only the prompt; target resolution,
read-only checks, conflict checks, and execution-time revalidation still apply. `--dry-run` takes
precedence when both options are present. For example, `mn delete project-notes --dry-run`
previews a deletion.

## Tag operations

<a name="tags"></a>

### List and modify page tags (`tags`)

```text
mn tags list [<tag-pattern>] [-l|--long] [--limit <positive-count>]
    [--notebook <notebook>]
mn tags show (<page-name> | --id <uuid-or-prefix>) [--notebook <notebook>]
mn tags add --tag <label>... (<page-name> | --id <uuid-or-prefix>)
    [--notebook <notebook>]
mn tags remove --tag <label>... (<page-name> | --id <uuid-or-prefix>)
    [--notebook <notebook>]
mn tags replace --tag <label>... (<page-name> | --id <uuid-or-prefix>)
    [--notebook <notebook>]
mn tags clear (<page-name> | --id <uuid-or-prefix>) [--notebook <notebook>]
```

`tags list` returns the distinct labels currently used by at least one page in canonical binary
order. Its optional argument is a Memoria Note glob over complete labels; `--long` adds the
distinct page usage count. `--limit` accepts a positive count and is applied after filtering
and sorting. Removing a label from its last page removes it from this catalog because
tags are page values, not independent entities. `tags show` writes one canonical label per line and
writes nothing for an untagged page.

`add`, `remove`, and `replace` require one or more literal `--tag` values. `clear` removes the
complete set. A mutation that produces the current set succeeds without advancing the page
revision. A concurrent page change is rejected; changed mutations update only the tag set, update
time, revision, and its derived index, leaving the Page ID, name, body, and creation time unchanged.
For example, `mn tags add meeting-notes --tag review` adds a literal label to the selected page.

## User configuration

<a name="config"></a>

### Inspect and configure the editor (`config`)

The user-configuration commands are independent of a workspace:

| Command | Behavior |
| --- | --- |
| `mn config path` | Show the configuration path and whether it exists |
| `mn config show` | Show file status, format version, stored editor selection, and effective command |
| `mn config validate` | Validate without writing; a missing file returns not-found |
| `mn config editor show` | Show only the editor selection and effective command |
| `mn config editor setup` | Interactively configure or replace the editor selection |
| `mn config editor unset` | Save an explicit unconfigured selection |

Read-only config commands do not create a missing file or repair invalid content. `editor setup`
requires interactive input and saves atomically after confirmation. Missing configuration and an
explicit `unset` selection are distinct states, although both require an editor override or setup
before `new` or `edit`.

`config.toml` is the only supported user configuration. A legacy `configuration.json` is
ignored and remains unchanged. Both files can coexist; retain the legacy file if an older
compatible application still needs it.

<a name="editor-options"></a>

### External editor options for `new` and `edit`

An editor argument may contain `{file}`, which is replaced with the temporary document path. If no
argument contains it, the path is appended. Arguments are passed directly to the child process.

For one invocation, `--editor` and repeatable `--editor-arg` options bypass all persisted editor
configuration:

```bash
mn edit project-notes --editor code --editor-arg=--wait --editor-arg={file}
```

Use the `=` form when an editor argument begins with `-`. `--editor-arg` is invalid without
`--editor`. An invocation override remains usable when `config.toml` is missing, invalid, or from an
unsupported future format.

Memoria Note waits for the editor process. A nonzero exit, unavailable executable, missing temporary
file, invalid UTF-8, validation failure, concurrent page change, or cancellation leaves notebook
content unchanged.

See [External editor setup](../user-guide.md#external-editor-and-user-configuration) for the
interactive workflow.

## Completion generators

<a name="completion-zsh"></a>

### Generate zsh completion (`completion zsh`)

```text
mn completion zsh [--query-deadline-ms <milliseconds>]
```

Writes a deterministic zsh completion function to standard output.

See [Shell completion](../completion/README.md#zsh-installation) for installation and the
[query deadline](../completion/README.md#query-deadline) for tuning.

<a name="completion-powershell"></a>

### Generate PowerShell completion (`completion powershell`)

```text
mn completion powershell [--query-deadline-ms <milliseconds>]
```

Writes a deterministic PowerShell native argument completer to standard output.

See [Shell completion](../completion/README.md#powershell-installation) for installation and the
[query deadline](../completion/README.md#query-deadline) for tuning.

Both generators write only the script to standard output, without initializing workspace,
user configuration, notebook, logs, or temporary application state. They accept the same
integer deadline override and use the same bounded read-only candidate provider.

## Versioned API

Use `mn api v1 --help` to explore the machine-readable interface. See the
[CLI API v1 reference](../cli-api/v1/README.md#operations) for the complete operation catalog.
