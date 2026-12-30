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

## Render the dynamic completion demo

Recording requires Linux, Python 3.11 or later, zsh 5.9 or later, a `C.UTF-8` locale, and a
working `mn` executable with its native SQLite library. Prepare a virtual environment once:

```bash
python3 -m venv artifacts/readme-demo/venv
artifacts/readme-demo/venv/bin/python -m pip install -r tools/readme-demo/requirements.txt
```

The dependencies are pinned in `requirements.txt`. Once installed, recording, rendering,
and verification require no network access. The font files in `fonts/` are local inputs.

From the repository root, generate a local preview and review artifacts:

```bash
artifacts/readme-demo/venv/bin/python tools/readme-demo/render.py \
  --executable cli/bin/Debug/net10.0/mn \
  --sample reference/samples/project-lantern.mnote \
  --output artifacts/readme-demo/dynamic-completion-preview.gif \
  --review-dir artifacts/readme-demo/preview
```

Use `dotnet build MemoriaNote.sln` before using the debug executable, or supply the path to an
explicit published Linux `mn`. The recorder checks the tracked sample via CLI API v1, copies it
into a temporary workspace, and generates `_mn` from that same executable. Actual `zsh -f -i`
with the generated adapter and provider receives each character, Tab, and Enter through a PTY.
The recorder validates the dynamic menus, executes notebook selection, lists the pages tagged
`release`, and reads the chosen page. Actual command output and the returned prompt are checked
against the sample. User application data, shell configuration, and the source notebook are isolated
from recording. The tool verifies that the original and temporary notebook bytes remain identical.

The five scenes follow one continuous notebook workflow:

| Scene | Key input | Expected result |
| --- | --- | --- |
| Notebook | `mn use pro<Tab><Enter>` | Completed notebook name and successful selection |
| Tags | `mn ls --tag <Tab>` | All six sample tags |
| Page list | `mn ls --tag rel<Tab><Enter>` | `release-checklist`, `release-schedule` |
| Pages matching a tag | `mn cat --tag release <Tab>` | Two release pages; zsh inserts the shared `release-` prefix |
| Read a page | `mn cat --tag release release-c<Tab><Enter>` | Complete `release-checklist` page body |

In the list and read scenes, the remaining characters are typed into the existing command line;
the actual Tab-completed value is executed with Enter. The short IDs shown beside page candidates
are descriptions supplied by the generated adapter. The commands select pages by name.

`recording.json` in the review directory contains base64-encoded terminal bytes, relative capture
and playback timestamps, terminal geometry, and the source notebook SHA-256. The five PNG files
show the completion menus and command output. Review these along with the GIF after any visual
change. The output GIF is published only after its size, frames, geometry, duration and loop are
checked. To update the distributed animation, use `reference/assets/readme/dynamic-completion.gif`
as the `--output` path.

### Rendering inputs

- Terminal: 72 columns × 10 rows, `xterm-256color`, fixed `lantern %` prompt.
- Font: Source Code Pro Regular and Bold, version 2.042, 19px terminal text, 26px line height;
  16–17px header text. SHA-256 of the regular and bold inputs respectively:
  `9f9664e2edf6f045c11e774f9bd0be6993971f2544a39061a5ce478b96b051f8` and
  `6f5a4a46a99ad1b92a8675e98f148272c8d2476fc0eb067247dd5eea6a3ad84c`.
  The fonts and [SIL Open Font License](fonts/SourceCodePro-OFL.txt) are included locally.
- Terminal state: pyte 0.8.2 with wcwidth 0.9.6, including cursor movement, erase/redraw,
  Unicode cell widths, ANSI 16/256-color and true-color attributes.
- Image encoding: Pillow 12.3.0, 908 × 356 pixels, Ink/Teal/Paper theme, a shared 256-color palette
  derived from the five scene images, no dithering, steady cursor, infinite loop.
- Timing: 50 ms per character, 200 ms before Tab, 1.1–2 seconds for the initial completion
  menus, 450 ms for unique completions, 1 second for notebook selection, 2.1 seconds for the
  page list, 3.8 seconds for the page body, and 1.3 seconds at the loop boundary. Playback is
  normalized independently of provider latency. Total duration is 18.45 seconds (maximum
  20 seconds); the size limit is 3 MiB.

The tool clears the real terminal between the notebook, list, and read commands. It preserves the
command line and displayed menu while narrowing a candidate. Both completion candidates and
command output are captured from zsh; the header reflects the actual Tab or Enter action. The
terminal font and palette are controlled inputs; visual reproduction does not require exact GIF
bytes across different host rasterizers or zsh patch versions.

## Verify the sample and assets

Use standard-library Python and the target executable for lightweight verification on Linux or
Windows (substitute `mn.exe` on Windows):

```bash
python tools/readme-demo/verify.py \
  --executable cli/bin/Debug/net10.0/mn \
  --sample reference/samples/project-lantern.mnote \
  --demo artifacts/readme-demo/dynamic-completion-preview.gif
python -m unittest discover --start-directory tools/readme-demo/tests
```

The optional `--demo` argument checks the specified GIF's signature, dimensions, trailer and
size. The standalone verifier checks all six canonical SVG files, their self-contained resources,
the 18 PNG signatures and dimensions, and the root README’s inline links and image paths.
The lightweight tests also resolve the README links against a clean layout containing only
`README.md`, `LICENSE`, and the public `reference/` tree, including exact path case and fragments. The sample is opened only through an isolated copy,
checked against the tracked source manifest and bodies, and checked for sidecars and size.
The ANSI rendering fixture also runs when the pinned Linux rendering dependencies are installed.
Normal CI verifies the sample, brand assets, and distributed GIF using the built CLI and
standard-library Python.
