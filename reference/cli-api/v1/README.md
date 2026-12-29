# MemoriaNote CLI API v1

MemoriaNote CLI API v1 is the stable machine-readable process interface. It lets an external
application perform one notebook, page, tag, transfer, archive, migration, or maintenance operation
per process invocation and receive a versioned JSON result with a stable error classification.

See [Schema and examples](#schema-and-examples) for the normative schemas and fixtures. The
[human CLI process contract](../../user-guide.md#automation-and-the-cli-process-contract)
describes stable human-command behavior; use API v1 for typed results.

## Invocation and scope

```text
mn api v1 <operation> [arguments] [options]
```

- `<operation>` is one registered lowercase dotted token, such as `pages.get`.
- The token is one process argument and exactly matches the response `operation` value.
- Resource-group forms such as `mn api v1 pages get` are not aliases.
- One invocation performs one operation. Batch, request JSON, persistent processes, and REST are
  outside v1.
- `--help` is human-readable command metadata and does not produce a JSON response.
- `config`, `completion`, product version, and the human-only `put` and `get` commands are outside
  v1.
- API operations do not prompt, open an editor, or read user `config.toml`.

### Target resolution

Workspace operations use `--workspace <directory>` when supplied and otherwise use the process
current directory. Relative paths are resolved from that current directory. Response paths are
lexically normalized absolute paths in the native operating-system form; they are not URI values
and are not resolved through symbolic links.

Notebook operations resolve one target in this order:

1. `--notebook <notebook>` selects that workspace-root notebook explicitly.
2. Without `--notebook`, the operation uses the selection in `mn-workspace.toml`.

An explicit target never falls back to the saved selection. Only `notebooks.select` changes the
selection.

Existing-page mutations require a complete lowercase UUID in `--id` and the current positive
revision in `--expected-revision`. Reads accept a name or UUID prefix only where shown in the
operation table.
Responses always return complete Page IDs.

### Page-body input

`pages.create` and `pages.update` require `--body-stdin`. Standard input must be redirected or
piped, contain strict UTF-8 without a byte-order mark, and contain exactly one complete page body.
Empty input is valid. Decoded line endings and a final line feed are preserved. v1 has no alternate
body argument and does not treat standard input as request JSON.

## Single-document response

A recognized non-streaming operation writes one compact UTF-8 JSON object followed by one LF to
standard output. It writes no BOM. Expected failures are JSON responses on standard output;
standard error is reserved for failures outside the recognized API boundary or when a response
cannot be published.

```json
{
  "format": "memorianote.cli-api",
  "version": 1,
  "operation": "pages.list",
  "outcome": "success",
  "exitStatus": 0,
  "data": {
    "pages": [],
    "hasMore": false
  },
  "warnings": []
}
```

The envelope fields are:

| Field | Contract |
| --- | --- |
| `format` | Exact string `memorianote.cli-api` |
| `version` | Integer `1` |
| `operation` | Exact registered dotted token |
| `outcome` | `success`, `failure`, `partial`, or `canceled` |
| `exitStatus` | Actual process exit status for a complete response |
| `data` | Operation-specific object; may be null on failure |
| `warnings` | Required array, including when empty |
| `error` | Omitted on success and required for other outcomes |

An error contains stable `code`, non-stable English `message`, and code-specific closed `details`.
Consumers branch on `code` and `details`, not message text or property order.

## Streaming response

Only `pages.list` and `pages.find` accept `--stream`. The option always selects LF-delimited NDJSON;
v1 never selects streaming from the result count, redirection, or terminal state.

An item record has `format: "memorianote.cli-api-stream"`, `version: 1`, the operation token,
`record: "item"`, a one-based gap-free `sequence`, and operation-specific `data`. Each item is
flushed after publication.

The final line is exactly one `record: "result"` object with `outcome`, `exitStatus`,
`emittedCount`, `hasMore`, `warnings`, and an `error` when not successful. A zero-result stream
still writes a terminal result. After one or more items, a validated query, storage, serialization,
or cancellation failure uses outcome `partial`, exit `6`, and an `operation.partial` error when a
terminal record can still be written.

A missing terminal record, sequence gap, or mismatched `emittedCount` means the response is
incomplete. Runtime termination or a broken pipe may prevent a terminal record.

## Common values

- API timestamps are UTC strings in exact `yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'` form.
- Managed notebook metadata `createTime` remains its lossless legacy string or null; v1 does not
  infer an instant from it.
- Search match offsets are zero-based UTF-16 code units in returned snippet text and never split a
  surrogate pair. `offsetUnit` is `utf16-code-unit`.
- JSON integers are numeric values, not strings.
- Known objects are closed by the schemas; unknown properties are rejected.
- Tag arrays use canonical UTF-8 byte order. A nullable projected tag array distinguishes an
  unrequested projection from an empty tag set.

## Operations

`[target]` below means optional `--workspace <directory>` and `--notebook <notebook>` options.
Each operation has a single-result schema named after its token in `schema/operations/`, for
example [`pages.get.schema.json`](schema/operations/pages.get.schema.json).

### Workspace and notebooks

| Operation | Syntax | Result data |
| --- | --- | --- |
| `workspace.status` | `workspace.status [--workspace <directory>]` | Workspace path, selection, status, subject, and nullable format version |
| `notebooks.list` | `notebooks.list [--workspace <directory>]` | Workspace path and ordinal notebook entries |
| `notebooks.create` | `notebooks.create <notebook> [--workspace <directory>]` | Created notebook descriptor; never changes selection |
| `notebooks.select` | `notebooks.select (<notebook> \| --root) [--workspace <directory>]` | Before/after selection and `changed` |
| `notebooks.metadata.get` | `notebooks.metadata.get [target]` | Notebook descriptor, managed metadata, and extension metadata |
| `notebooks.metadata.update` | `notebooks.metadata.update` with exactly one update option `[target]` | Field, before/after value, and `changed` |

Metadata update options are `--title <value>`, `--description <value>`, `--author <value>`,
`--tag <value>`, and `--read-only <true|false>`. A value of `-` is literal; it is not an input
sentinel.

`workspace.status` returns complete state data for root, ready, read-only, missing, invalid, and
unsupported states. Missing and invalid targets use a nonzero exit while retaining the state data.
Notebook list entry failures remain entry status values and do not fail the whole collection.

### Maintenance, archive, migration, and transfer

| Operation | Syntax | Result data and rule |
| --- | --- | --- |
| `notebooks.check` | `notebooks.check <source>` | Read-only complete layered validation report |
| `notebooks.repair` | `notebooks.repair <source> --output <notebook>` | Preflight, issues, counts, fingerprint, validation, and publication state; source is unchanged |
| `notebooks.backup` | `notebooks.backup <archive> [target]` | Source, archive path, counts, publication state, and archive validation |
| `notebooks.restore` | `notebooks.restore <archive> --target <notebook> [--dry-run] [--workspace <directory>]` | Destination, counts, validation, and publication state; selection is unchanged |
| `notebooks.migrate` | `notebooks.migrate <source> --output <notebook> [--resolution <file>] [--dry-run] [--report-level error\|warning\|info]` | Complete counts, filtered issues, fingerprint, and publication state |
| `notebooks.import` | `notebooks.import <directory> [--extension <suffix>]... [--strip-extension] [--on-conflict fail\|skip\|replace] [--dry-run] [target]` | Target, naming/conflict modes, counts, and `changed` |
| `notebooks.export` | `notebooks.export <directory> [--append-txt] [--name-conflict fail\|id-suffix] [target]` | Source, naming/conflict modes, count, and destination publication |

Archive operations use file paths so JSON standard output never competes with binary archive
streams. Check, repair, migration, and archive issue codes belong to their data report registries,
not the top-level error registry. A completed invalid check or refused repair returns complete data
with exit `2`; a validated partial migration returns available data with exit `6`.

### Page reads and queries

| Operation | Syntax | Result data and default |
| --- | --- | --- |
| `pages.get` | `pages.get (<page-name> \| --id <uuid-or-prefix>) [--tag <pattern>]... [--untagged] [target]` | Complete page identity, timestamps, revision, tags, and body |
| `pages.list` | `pages.list [<name-pattern>] [--sort name\|updated\|created] [--reverse] [--limit <count>] [--include-tags] [--tag <pattern>]... [--untagged] [--stream] [target]` | Body-free summaries and `hasMore`; default sort `name`, no default limit |
| `pages.find` | `pages.find <keyword>... [--sort name\|updated] [--limit <count>] [--case-sensitive] [--no-snippet] [--name <pattern>] [--tag <pattern>]... [--untagged] [--stream] [target]` | Identity, update timestamp, nullable snippet, and `hasMore`; default limit 20, maximum 1000 |

Name, body, and tag filters are combined with AND. `--tag` and `--untagged` are mutually exclusive.
Single-document list/find completes the whole document in a private spool before publishing it.
Use `--stream` for incremental publication.

### Page mutations

| Operation | Syntax | Result data and rule |
| --- | --- | --- |
| `pages.create` | `pages.create <page-name> --body-stdin [--tag <label>]... [target]` | Complete new page snapshot, new Page ID, revision 1 |
| `pages.update` | `pages.update --id <page-id> --expected-revision <revision> --body-stdin [--tag <pattern>]... [--untagged] [target]` | Previous/current revision, `changed`, and update timestamp |
| `pages.rename` | `pages.rename --id <page-id> --expected-revision <revision> <new-name> [--tag <pattern>]... [--untagged] [target]` | Stable Page ID, new name, revision, and `changed` |
| `pages.delete` | `pages.delete --id <page-id> --expected-revision <revision> (--execute \| --dry-run) [--tag <pattern>]... [--untagged] [target]` | Revision, `changed`, `dryRun`, and `deleted` |

Mutation tag filters are preconditions and do not edit tags. Only `pages.create --tag` specifies
literal initial labels. Revision conflict returns `page.revision_conflict` and does not guess an
`actualRevision`; fetch a new snapshot with `pages.get`.

### Tags

| Operation | Syntax | Result data and rule |
| --- | --- | --- |
| `tags.list` | `tags.list [<tag-pattern>] [--limit <count>] [target]` | Canonical labels and usage counts |
| `tags.get` | `tags.get (<page-name> \| --id <uuid-or-prefix>) [target]` | Page identity, revision, and canonical tags |
| `tags.add` | `tags.add --id <page-id> --expected-revision <revision> --tag <label>... [target]` | Atomic tag mutation result |
| `tags.remove` | `tags.remove --id <page-id> --expected-revision <revision> --tag <label>... [target]` | Atomic tag mutation result |
| `tags.replace` | `tags.replace --id <page-id> --expected-revision <revision> --tag <label>... [target]` | Atomic replacement result |
| `tags.clear` | `tags.clear --id <page-id> --expected-revision <revision> [target]` | Atomic empty-set result |

Tag mutation data contains Page ID, name, previous/current revision, `changed`, and the complete
resulting tag set. A request that already matches the stored set succeeds without changing the
revision.

## Exit status and errors

| Exit | Classification | Outcome |
| ---: | --- | --- |
| `0` | Success | `success` |
| `1` | Unexpected internal failure | `failure` |
| `2` | Request validation or completed invalid report | `failure` |
| `3` | Not found | `failure` |
| `4` | Conflict or refusal | `failure` |
| `5` | Storage or external I/O | `failure` |
| `6` | Validated partial publication or operation | `partial` |
| `130` | Cancellation before publication | `canceled` |

One known error code maps to one exit status. Consumers that encounter a future unknown code fall
back to `exitStatus`.

| Code | Exit | Detail fields |
| --- | ---: | --- |
| `internal.unexpected` | 1 | Empty object |
| `request.invalid` | 2 | Optional `argument`, optional `option` |
| `request.stdin_required` | 2 | Empty object |
| `request.stdin_terminal` | 2 | Empty object |
| `request.invalid_encoding` | 2 | `expected` = `utf-8-no-bom` |
| `workspace.path_invalid` | 2 | Optional `path` |
| `workspace.path_not_directory` | 2 | `path` |
| `workspace.configuration_invalid` | 2 | `workspacePath` |
| `workspace.configuration_unsupported` | 2 | `workspacePath`, optional `formatVersion` |
| `notebook.name_invalid` | 2 | `name` |
| `notebook.invalid` | 2 | `path` |
| `notebook.legacy_format` | 2 | `path`, `formatVersion` |
| `notebook.unsupported_format` | 2 | `path`, optional `formatVersion` |
| `notebook.check_issues` | 2 | `issueCount` |
| `notebook.repair_refused` | 2 | `issueCount` |
| `page.invalid_id` | 2 | Optional page selector |
| `page.invalid_name` | 2 | Empty object |
| `page.invalid_revision` | 2 | Optional `expectedRevision` |
| `page.query.invalid_filter` | 2 | Optional `field` |
| `page.query.invalid_limit` | 2 | `minimum`, optional `maximum`, optional `actual` |
| `page.query.invalid_sort` | 2 | Optional `actual`, `allowed` |
| `page.search.invalid_query` | 2 | Optional `field` |
| `tag.invalid_label` | 2 | Zero-based `index`; label is not echoed |
| `tag.invalid_pattern` | 2 | Zero-based `index`; pattern is not echoed |
| `tag.filter_conflict` | 2 | Empty object |
| `metadata.invalid_change` | 2 | Optional `field` |
| `archive.source_invalid` | 2 | `sourcePath` |
| `archive.validation_failed` | 2 | `archivePath`, `classification`, `issueCount` |
| `import.invalid_extension` | 2 | Zero-based `index` |
| `import.invalid_encoding` | 2 | `sourceDirectory` |
| `import.invalid_page_name` | 2 | `sourceDirectory` |
| `migration.invalid_source` | 2 | `sourcePath`, optional `detectedFormat` |
| `migration.invalid_resolution` | 2 | `resolutionPath` |
| `migration.unsupported_source` | 2 | `sourcePath`, optional `detectedFormat` |
| `migration.current_source` | 2 | `sourcePath`, `formatVersion` |
| `workspace.not_found` | 3 | `workspacePath` |
| `notebook.not_found` | 3 | `workspacePath`, `name`, `path` |
| `page.not_found` | 3 | Exactly one of `pageId`, `pageIdPrefix`, `pageName` |
| `source.not_found` | 3 | `path` |
| `workspace.selection_missing` | 4 | `workspacePath` |
| `notebook.destination_conflict` | 4 | `path` |
| `notebook.read_only` | 4 | `path` |
| `notebook.busy` | 4 | `path` |
| `page.ambiguous_id_prefix` | 4 | `pageIdPrefix` |
| `page.name_conflict` | 4 | Optional conflicting `pageId`; name is not echoed |
| `page.revision_conflict` | 4 | `pageId`, `expectedRevision` |
| `page.tag_mismatch` | 4 | `pageId` |
| `destination.conflict` | 4 | `path` |
| `import.duplicate_input_name` | 4 | `sourceDirectory` |
| `import.existing_page_conflict` | 4 | Target notebook descriptor |
| `import.ambiguous_page_conflict` | 4 | Target notebook descriptor |
| `export.name_conflict` | 4 | `destinationPath` |
| `migration.source_busy` | 4 | `sourcePath` |
| `storage.failure` | 5 | Optional safe `pathRole` |
| `archive.integrity_failure` | 5 | `pathRole` |
| `migration.integrity_failure` | 5 | `destinationPath` |
| `operation.timeout` | 5 | Optional `timeoutSeconds` |
| `operation.partial` | 6 | `emittedCount` or `completedCount`, and `causeCode` |
| `operation.canceled` | 130 | Empty object |

## Schema and examples

The package uses JSON Schema Draft 2020-12:

- [`schema/common.schema.json`](schema/common.schema.json) defines envelopes, errors, values, and
  result objects.
- `schema/operations/` contains one single-document schema per operation, for example
  [`pages.get.schema.json`](schema/operations/pages.get.schema.json).
- `schema/stream/` contains item and terminal schemas for `pages.list`
  ([item](schema/stream/pages.list.item.schema.json), [result](schema/stream/pages.list.result.schema.json))
  and `pages.find` ([item](schema/stream/pages.find.item.schema.json), [result](schema/stream/pages.find.result.schema.json)).
- `examples/valid/` contains one document per operation and both NDJSON forms, for example
  [`pages.get.json`](examples/valid/pages.get.json) and [`pages.find.ndjson`](examples/valid/pages.find.ndjson).
- `examples/invalid/` contains a rejected counterpart for every schema form, for example
  [`pages.get.json`](examples/invalid/pages.get.json) and [`pages.find.ndjson`](examples/invalid/pages.find.ndjson).

Schema `$id` values use the logical raw repository location. `$ref` values are relative so a
checkout or tagged source archive can validate the complete package offline after registering
`common.schema.json` by its `$id`.

## Compatibility and support

API v1 is stable. Within v1, MemoriaNote will not make these breaking changes:

- remove, rename, re-segment, or change the meaning of an existing operation token;
- add a required argument or option to an existing operation;
- remove or rename a field, change its type, nullability, or meaning, or add a required field;
- change a closed enum, error classification, exit status, stream placement, or framing rule; or
- change the representation of timestamps, IDs, paths, or text offsets.

New independently namespaced operations, optional options, and error codes may be added when they
do not alter an existing operation schema. Consumers must reject unknown properties under the
published closed schemas and fall back to `exitStatus` for an unknown error code.

A future API v2 will be registered side-by-side with `mn api v1`; an unsupported version is never
interpreted as a nearby version. v1 has no calendar-based end-of-life. Removing it requires a
separate product major release, an explicit deprecation decision, and release documentation.
