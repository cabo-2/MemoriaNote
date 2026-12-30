# README sample and demo tools

## Create the sample notebook

The trusted sources are [`sample/manifest.json`](sample/manifest.json) and the three UTF-8
Markdown page bodies beside it. From the repository root, use Python 3.11 or later and an
explicit built or published `mn` executable:

```bash
python tools/readme-demo/create_sample.py \
  --executable /path/to/mn \
  --output /tmp/project-lantern.mnote
```

Substitute the path to the intended current executable. The script stages a new notebook and
validates its format, metadata, page bodies, Page IDs, tag counts, size and sidecars through
CLI API v1 before publishing it to an unused output path on the same filesystem (hard-link
support is required for exclusive publication). It uses an isolated application-data directory.

For a deliberate sample update, review the source text and verified output before replacing
`reference/samples/project-lantern.mnote`. Creating a notebook assigns new Page IDs and creation
timestamps through the public CLI. Demo regeneration uses the tracked sample as its input, so its
Page IDs remain stable between recordings.
