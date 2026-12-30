# Sample notebook

[Project Lantern](project-lantern.mnote) is a small, fictional project release plan for trying
Memoria Note's page, tag, search, and dynamic shell completion features.

| Page | Tags |
| --- | --- |
| `release-checklist` | `active`, `release`, `task` |
| `release-schedule` | `active`, `release`, `schedule` |
| `review-notes` | `meeting`, `review` |

All page content is original synthetic data created for Memoria Note. The sample is distributed
under the repository's [MIT License](../../LICENSE). Its notebook format is version 2.

## Try the sample

From the repository or extracted release directory, copy the notebook into a new workspace.
For example, in zsh or Bash:

```bash
mkdir lantern-demo
cp reference/samples/project-lantern.mnote lantern-demo/
cd lantern-demo
mn use project-lantern
mn ls --show-tags
mn find release --tag active
mn cat release-checklist
```

In PowerShell:

```powershell
New-Item -ItemType Directory lantern-demo
Copy-Item reference/samples/project-lantern.mnote lantern-demo/
Set-Location lantern-demo
mn use project-lantern
mn ls --show-tags
mn find release --tag active
mn cat release-checklist
```

Use the workspace copy for changes. See the [user guide](../user-guide.md) and
[shell completion guide](../completion/README.md) for setup and usage.
