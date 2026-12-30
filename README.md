# Memoria Note

**Your notes, at home in the terminal.**

Memoria Note is a lightweight, database-backed command-line notepad. Keep pages and tags in
local SQLite notebook files, find the information you need from the terminal, and write in your
preferred external editor.

![Terminal demo selecting Project Lantern, completing a tag and page name, and showing the page list and body](reference/assets/readme/dynamic-completion.gif)

*Dynamic completion in zsh, demonstrated with the [Project Lantern sample notebook](reference/samples/project-lantern.mnote).
PowerShell also supports the same dynamic candidate types. See the [shell completion guide](reference/completion/README.md).*

Follow the [sample guide](reference/samples/README.md) to copy the notebook into a workspace. Run
the same commands shown in the demo from that workspace.

```console
mn use project-lantern.mnote
mn ls --tag release
mn cat --tag release release-checklist
```

The shell can suggest the notebook, the `release` tag, and matching page names as you type.

## Why Memoria Note

- **Local ownership.** Keep your notebooks as `.mnote` SQLite files in directories you control.
- **Organize and find.** Classify pages with tags, filter by name and tag, and search page bodies.
- **Your editor, your workflow.** Create and edit plain-text pages using your preferred external editor.
- **Data protection.** Create validated backups, restore to new notebooks, and check or repair notebook data.
- **Terminal-friendly automation.** Use shell completion, predictable exit statuses, and the versioned JSON CLI API.

## Get started

Download the archive for your platform and `SHA256SUMS` from the
[latest GitHub Release](https://github.com/cabo-2/MemoriaNote/releases/latest).

| Platform | Archive |
| --- | --- |
| Linux x64 | `mn-v<version>-linux-x64.tar.gz` |
| Windows x64 | `mn-v<version>-win-x64.zip` |

The archives contain the Native AOT executable and its platform-native SQLite library. Keep the
complete extracted directory together. A separate .NET runtime is unnecessary.

Replace `<version>` below with the version number of your download. Verify its checksum before
extracting it. See the [installation guide](reference/user-guide.md#installation-update-and-uninstall)
for detailed installation, update, rollback, and uninstall instructions.

### Linux

Verify the checksum with the downloaded archive and `SHA256SUMS` in the same directory.

```bash
sha256sum --ignore-missing --check SHA256SUMS
```

Confirm that the downloaded archive reports `OK`. For a first installation, extract it and add
a link to the executable in your local binary directory.

```bash
version='<version>'
tar -xzf "mn-v${version}-linux-x64.tar.gz"
mkdir -p "$HOME/.local/lib/memoria-note" "$HOME/.local/bin"
mv "mn-v${version}-linux-x64" "$HOME/.local/lib/memoria-note/$version"
ln -s "$HOME/.local/lib/memoria-note/$version/mn" "$HOME/.local/bin/mn"
mn --version
```

Ensure `$HOME/.local/bin` is on `PATH`.

### Windows

In PowerShell, calculate the archive checksum and compare it with the matching entry in `SHA256SUMS`.

```powershell
$version = '<version>'
Get-FileHash ".\mn-v${version}-win-x64.zip" -Algorithm SHA256
Select-String -SimpleMatch "mn-v${version}-win-x64.zip" .\SHA256SUMS
```

Confirm that the hexadecimal digests match, ignoring letter case. Extract the complete archive
to a versioned directory, such as `%LOCALAPPDATA%\Programs\MemoriaNote\<version>`. Add that directory
to your user `PATH` and open a new terminal to verify the installation.

```powershell
mn.exe --version
```

### Your first notebook

Create a workspace and a notebook, select the notebook, and configure your editor.

```console
mkdir notes
cd notes
mn create work
mn use work
mn config editor setup
```

Choose your installed editor during setup, then create your first page.

```console
mn new meeting-notes --tag project --tag active
```

When the editor opens, write a few lines, such as `Review the release checklist.`, then save and
close the editor. Use `mn cat` to read the saved page.

```console
mn cat meeting-notes
```

Run `mn status` to inspect your current workspace and notebook. See the
[user guide quick start](reference/user-guide.md#quick-start) for more operations, or start with the
[Project Lantern sample](reference/samples/README.md) to explore an existing notebook.

## Core workflows

With the `work` notebook selected and the `meeting-notes` page created in the quick start, these
commands organize, search, edit, and back up your notes. Run them one at a time.

```console
mn tags add meeting-notes --tag review
mn ls --tag project --show-tags
mn find release --tag active
mn edit meeting-notes
mn notebooks backup work-backup.zip --notebook work
```

Choose a new archive filename for each backup and keep verified backups independently of the live
notebook. The [data protection guide](reference/data-protection/README.md) covers backup, restore,
text transfer, and recovery. The [command reference](reference/command/README.md) covers command
syntax and options.

## Automation and completion

Shell completion combines static command metadata, native path completion, and dynamic notebook,
page, Page ID, and tag candidates. Generate the adapter from the `mn` executable you use.

```console
mn completion zsh
mn completion powershell
```

Follow the [shell-specific installation instructions](reference/completion/README.md) to activate
the appropriate adapter. Regenerate installed adapters when switching releases.

For scripts and external applications, the [CLI API v1](reference/cli-api/v1/README.md) provides a
stable JSON process interface. From the `notes` workspace, inspect its selection and stream the page list.

```console
mn api v1 workspace.status
mn api v1 pages.list --notebook work --stream
```

The [CLI process contract](reference/user-guide.md#automation-and-the-cli-process-contract)
documents exit statuses, standard streams, and automation conventions.

## Documentation

| I want to... | Read |
| --- | --- |
| Install, configure, and use Memoria Note | [User guide](reference/user-guide.md) |
| Learn command syntax and options | [Command reference](reference/command/README.md) |
| Try an existing notebook | [Project Lantern sample](reference/samples/README.md) |
| Set up zsh or PowerShell completion | [Shell completion](reference/completion/README.md) |
| Back up, restore, or transfer text | [Data protection and recovery](reference/data-protection/README.md) |
| Check or repair a problematic notebook | [Notebook check and repair](reference/maintenance/notebook-check-and-repair.md) |
| Open an older format 1 notebook | [Migrate notebook format 1 to format 2](reference/migration/schema-v1-to-v2.md) |
| Automate workflows through JSON | [CLI API v1](reference/cli-api/v1/README.md) |
| Understand the current notebook format | [Notebook schema v2](reference/notebook/v2/schema.md) |
| Understand the backup archive format | [Archive v1 format](reference/archive/v1/README.md) |
| Inspect release identity and compatibility | [Release manifest v1 schema](reference/release/release-manifest-v1.schema.json) |
| Verify artifacts before a release | [Release artifact verification](reference/release/artifact-verification.md) |
| Use the logo and icons | [Brand assets](reference/assets/brand/README.md) |

## Supported environments

| Release artifact | Supported operating system |
| --- | --- |
| `linux-x64` | Ubuntu 24.04 or later on x64 |
| `win-x64` | x64 Windows versions supported by .NET 10 |

Shell completion supports zsh 5.9 or later and PowerShell 7.6 or later (`pwsh`). The release
distribution consists of the two Native AOT archives above. Keep notebooks on a local filesystem
for reliable SQLite behavior. See the [supported release artifacts](reference/user-guide.md#supported-release-artifacts)
and [limitations](reference/user-guide.md#limitations) for the full support boundary.

## Build from source

Building requires the .NET 10 SDK. Run the build and test commands from the
[source repository](https://github.com/cabo-2/MemoriaNote) root.

```bash
dotnet build MemoriaNote.sln
dotnet test MemoriaNote.sln --no-build
```

## License

Memoria Note is licensed under the [MIT License](LICENSE).
