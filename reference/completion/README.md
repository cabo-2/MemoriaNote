# Memoria Note shell completion

Memoria Note provides generated completion adapters for zsh and PowerShell. Each adapter combines
static command metadata with bounded, read-only notebook, page, Page ID, and tag candidates from
the installed `mn` executable.

| Shell | Minimum supported version | Generator command |
| --- | --- | --- |
| zsh | 5.9 | `mn completion zsh` |
| PowerShell, launched as `pwsh` | 7.6 | `mn completion powershell` |

Bash, fish, Windows PowerShell 5.1 (`powershell.exe`), and PowerShell 7.5 or earlier are not
supported. `pwsh` is the supported process name, but it is not an alias for the public
`powershell` generator name.

Generate an adapter from the same `mn` release that will provide its dynamic candidates. Regenerate
every installed adapter after updating or rolling back Memoria Note. A release mismatch or provider
protocol mismatch silently removes dynamic candidates instead of preventing normal command entry.
The release-coupled candidate provider protocol is revision `1`, an internal adapter contract.
For versioned external automation, use [CLI API v1](../cli-api/v1/README.md).

## Query deadline

The generated adapters use a 200 ms read-only candidate query deadline by default. The deadline
covers notebook recognition, opening, and the candidate query; it does not include process startup,
command parsing before the operation, protocol decoding, shell registration, or terminal rendering.

Run the fixed diagnostic in the target workspace when storage is slower than expected:

```console
mn notebooks benchmark --workspace /path/to/workspace
```

If the diagnostic recommends a value greater than 200 ms, regenerate each installed adapter with
the recommended integer from 1 through 5,000:

```console
mn completion zsh --query-deadline-ms 500
mn completion powershell --query-deadline-ms 500
```

The benchmark creates and removes only its own deterministic temporary notebook. Its recommendation
is specific to the measured machine, filesystem, workspace location, and load.

## zsh installation

Install the generated function in a user-owned directory:

```zsh
mkdir -p "$HOME/.local/share/zsh/site-functions"
mn completion zsh > "$HOME/.local/share/zsh/site-functions/_mn"
```

Add that directory to `fpath` before `compinit` in `~/.zshrc`:

```zsh
fpath=("$HOME/.local/share/zsh/site-functions" $fpath)
autoload -Uz compinit
compinit
```

If `.zshrc` already invokes `compinit`, add only the `fpath` assignment before that invocation.
Start a new zsh after changing the configuration.

To use an explicit query deadline, overwrite the same generated file:

```zsh
mn completion zsh --query-deadline-ms 500 \
  > "$HOME/.local/share/zsh/site-functions/_mn"
```

### zsh update, rollback, and removal

After changing the active `mn` version, regenerate `_mn` with that active executable and start a
new shell. If the selected older executable cannot generate the adapter, remove it. For removal,
delete `_mn` and remove the `fpath` entry if the directory is no longer used. Completion installation
and removal do not change notebooks, workspace selection, or user configuration.

## PowerShell installation

Use `pwsh` 7.6 or later. Confirm the process and version before installation:

```powershell
pwsh -NoLogo -Command '$PSVersionTable.PSVersion'
```

Generate a user-owned script beside the current-user, current-host profile:

```powershell
$profileDirectory = Split-Path -Parent $PROFILE.CurrentUserCurrentHost
$completionDirectory = Join-Path $profileDirectory 'completions'
$completionScript = Join-Path $completionDirectory 'MemoriaNote.ps1'
New-Item -ItemType Directory -Force -Path $completionDirectory | Out-Null
mn completion powershell > $completionScript
```

Create the profile when it does not exist, then edit it with a text editor:

```powershell
New-Item -ItemType Directory -Force -Path $profileDirectory | Out-Null
if (-not (Test-Path $PROFILE.CurrentUserCurrentHost)) {
    New-Item -ItemType File -Path $PROFILE.CurrentUserCurrentHost | Out-Null
}
```

Add this dot-source line to `$PROFILE.CurrentUserCurrentHost`:

```powershell
. (Join-Path (Split-Path -Parent $PROFILE.CurrentUserCurrentHost) 'completions/MemoriaNote.ps1')
```

Start a new `pwsh` session and complete `mn ` to verify registration. Do not pipe generated output
to `Invoke-Expression`; keeping the script in a user-owned file makes its source and update boundary
explicit. Memoria Note does not create, edit, or delete the PowerShell profile.

PowerShell execution policy or an organization policy can prevent profile scripts from running.
Use `Get-ExecutionPolicy -List` to inspect the effective settings and follow the policy approved for
the machine. Do not weaken an organization-managed policy solely to enable completion.

To use an explicit query deadline, overwrite the same generated file:

```powershell
$completionDirectory = Join-Path `
    (Split-Path -Parent $PROFILE.CurrentUserCurrentHost) 'completions'
$completionScript = Join-Path $completionDirectory 'MemoriaNote.ps1'
mn completion powershell --query-deadline-ms 500 > $completionScript
```

### PowerShell update, rollback, and removal

After changing the active `mn` version, regenerate `MemoriaNote.ps1` with that active executable and
start a new `pwsh` session. Generated adapters resolve an application named `mn`; aliases, functions,
and cmdlets are not used as the dynamic provider.

If the selected older executable does not support the PowerShell generator, remove its profile
dot-source line and generated script.

PowerShell does not expose a public command to unregister one native argument completer. To remove
Memoria Note completion, delete the dot-source line from the profile, remove the generated script,
and start a new `pwsh` session:

```powershell
$completionDirectory = Join-Path `
    (Split-Path -Parent $PROFILE.CurrentUserCurrentHost) 'completions'
$completionScript = Join-Path $completionDirectory 'MemoriaNote.ps1'
Remove-Item $completionScript
```

Removing the script without removing the profile line can produce a profile error in the next
session. An already-running session can retain its registration until that session exits.

## Candidate behavior and failure fallback

Completion candidates are advisory. Selecting a candidate does not bypass the normal command's
current-state validation, conflict checks, or authorization. New notebook names, new page names,
and new tag labels remain free input where the command creates a value.

File, directory, and executable positions use each shell's native completion. The Memoria Note
provider does not enumerate the filesystem. When a PowerShell native completer returns no result,
PowerShell can offer its own filesystem fallback; those entries are shell-native rather than
Memoria Note dynamic candidates.

Missing selection, missing or corrupt notebooks, query deadline expiry, provider startup failure,
nonzero exit, malformed output, and protocol mismatch silently discard dynamic candidates. Static
commands, options, fixed values, native path completion, and normal command entry remain available.

## Troubleshooting

- Confirm `mn --version` comes from the intended release, then regenerate the adapter.
- In PowerShell, use `Get-Command mn -CommandType Application` to inspect the provider executable
  and `$PSVersionTable.PSVersion` to confirm version 7.6 or later.
- In zsh, confirm the completion directory appears in `fpath` before `compinit` runs.
- In PowerShell, confirm the generated file exists, the profile contains the dot-source line, and
  the current execution policy permits the profile to run.
- If dynamic candidates are consistently empty on slower storage, run `mn notebooks benchmark` in
  the target workspace and regenerate with its recommendation.
- Do not edit the generated adapter. Change the installation or deadline command and regenerate it.

See the command reference for the [zsh](../command-reference.md#completion-zsh) and
[PowerShell](../command-reference.md#completion-powershell) generators, and the user guide for the
[standard-stream contract](../user-guide.md#standard-streams). For release qualification, see the
[artifact verification checklist](../release/artifact-verification.md).
