#!/usr/bin/env python3
"""Verify published Memoria Note executables and release archives."""

from __future__ import annotations

import argparse
import hashlib
import json
import os
import shutil
import stat
import subprocess
import sys
import tarfile
import tempfile
import zipfile
from dataclasses import dataclass
from pathlib import Path, PurePosixPath
from typing import Callable, Sequence


from release_documents import (
    committed_documents, validate_document_bytes, validate_inventory,
    validate_offline_links, validate_relative_path,
)
from release_manifest import (
    COMMIT_PATTERN, MANIFEST_PATH, create_manifest, load_compatibility, load_schema,
    read_json, validate_manifest,
)


SCHEMA_VERSION = 3
SUPPORTED_RIDS = ("linux-x64", "win-x64")
SUPPORTED_DEPLOYMENT_KINDS = ("self-contained", "native-aot")
DEFAULT_TIMEOUT_SECONDS = 20.0
COMPLETION_INTEGRATION_DEADLINE_MILLISECONDS = 2000
EDITOR_TEXT_ENVIRONMENT_VARIABLE = "MEMORIA_NOTE_ARTIFACT_EDITOR_TEXT"


class VerificationError(RuntimeError):
    """Reports an artifact contract failure."""


@dataclass(frozen=True)
class CommandResult:
    arguments: tuple[str, ...]
    exit_code: int
    standard_output: bytes
    standard_error: bytes


@dataclass(frozen=True)
class DistributionArtifact:
    tag: str
    version: str
    rid: str
    deployment_kind: str
    source_commit: str
    archive: Path
    archive_root: str


@dataclass(frozen=True)
class PackageArtifact(DistributionArtifact):
    publish_directory: Path
    executable: Path
    publish_log: Path
    warnings: tuple[str, ...]
    checksum_file: Path
    sha256: str


@dataclass(frozen=True)
class ArchiveMember:
    name: str
    is_directory: bool
    mode: int


@dataclass(frozen=True)
class CrossShellCompletionScenario:
    label: str
    tokens: tuple[str, ...]
    powershell_input: str
    candidate_kind: str


@dataclass(frozen=True)
class ZshCompletionCandidate:
    value: str
    rendered_display: str


SmokeRunner = Callable[[Path, str, str, str, Path, float], None]

CROSS_SHELL_COMPLETION_SCENARIOS = (
    CrossShellCompletionScenario(
        "dynamic-notebook",
        ("mn", "use", "art"),
        "mn use art",
        "notebook",
    ),
    CrossShellCompletionScenario(
        "dynamic-page",
        ("mn", "ls", "Pa"),
        "mn ls Pa",
        "page-name-pattern",
    ),
    CrossShellCompletionScenario(
        "dynamic-tag",
        ("mn", "ls", "--tag", "act"),
        "mn ls --tag act",
        "tag-pattern",
    ),
    CrossShellCompletionScenario(
        "dynamic-tagged-page",
        ("mn", "ls", "--tag", "active", "Pa"),
        "mn ls --tag active Pa",
        "page-name-pattern",
    ),
    CrossShellCompletionScenario(
        "dynamic-page-id",
        ("mn", "cat", "--id", ""),
        "mn cat --id ",
        "page-id",
    ),
    CrossShellCompletionScenario(
        "dynamic-unsafe-page",
        ("mn", "edit", "Other"),
        "mn edit Other",
        "page-name",
    ),
)


def parse_arguments(arguments: Sequence[str]) -> argparse.Namespace:
    parser = argparse.ArgumentParser(
        description=(
            "Run black-box smoke scenarios against explicit published executables "
            "and optionally verify an NCLI-650b release package."
        )
    )
    subparsers = parser.add_subparsers(dest="mode", required=True)

    smoke = subparsers.add_parser(
        "smoke",
        help="Run the shared smoke scenarios against one explicit executable.",
    )
    add_common_options(smoke)
    smoke.add_argument(
        "--executable",
        required=True,
        help="Absolute path of the published executable to verify.",
    )

    package = subparsers.add_parser(
        "package",
        help=(
            "Verify one package result, then smoke-test its publish directory "
            "and clean archive extraction."
        ),
    )
    add_common_options(package)
    package.add_argument(
        "--package-results",
        required=True,
        help="Path to package-results.json produced by package-release.py.",
    )
    package.add_argument(
        "--publish-executable",
        required=True,
        help=(
            "Explicit publish executable path; it must identify the same file "
            "recorded in package-results.json."
        ),
    )
    package.add_argument("--repository-root", type=Path, default=Path(__file__).resolve().parents[2])
    distribution = subparsers.add_parser(
        "distribution", help="Verify both downloaded native release archives against their source commit.",
    )
    distribution.add_argument("--tag", required=True)
    distribution.add_argument("--source-commit", required=True)
    distribution.add_argument("--directory", required=True, type=Path)
    distribution.add_argument("--repository-root", type=Path, default=Path(__file__).resolve().parents[2])
    return parser.parse_args(arguments)


def add_common_options(parser: argparse.ArgumentParser) -> None:
    parser.add_argument(
        "--rid",
        required=True,
        choices=SUPPORTED_RIDS,
        help="Runtime identifier of the executable under test.",
    )
    parser.add_argument(
        "--deployment-kind",
        choices=SUPPORTED_DEPLOYMENT_KINDS,
        default="self-contained",
        help=(
            "Deployment layout of the executable under test "
            "(default: self-contained)."
        ),
    )
    parser.add_argument(
        "--expected-version",
        required=True,
        help="Expected suffix-free product version, such as 0.2.0.",
    )
    parser.add_argument(
        "--temporary-root",
        help="Existing directory beneath which isolated verification state is created.",
    )
    parser.add_argument(
        "--timeout-seconds",
        type=positive_number,
        default=DEFAULT_TIMEOUT_SECONDS,
        help=(
            "Timeout applied to each CLI command "
            f"(default: {DEFAULT_TIMEOUT_SECONDS:g})."
        ),
    )
    parser.add_argument(
        "--cleanup-on-failure",
        action="store_true",
        help="Delete temporary verification state after a failure.",
    )


def positive_number(value: str) -> float:
    parsed = float(value)
    if parsed <= 0:
        raise argparse.ArgumentTypeError("must be greater than zero")
    return parsed


def validate_expected_version(version: str) -> None:
    components = version.split(".")
    if len(components) != 3 or any(
        not component.isdigit()
        or (len(component) > 1 and component.startswith("0"))
        for component in components
    ):
        raise VerificationError(
            "expected version must use <major>.<minor>.<patch> with no leading zeros"
        )


def resolve_existing_file(value: str, description: str) -> Path:
    path = Path(value).resolve()
    if not path.is_file():
        raise VerificationError(f"{description} does not exist: {path}")
    return path


def resolve_temporary_root(value: str | None) -> Path | None:
    if value is None:
        return None
    path = Path(value).resolve()
    if not path.is_dir():
        raise VerificationError(f"temporary root does not exist: {path}")
    return path


def create_verification_root(parent: Path | None) -> Path:
    return Path(
        tempfile.mkdtemp(
            prefix="MemoriaNote artifact smoke 日本語 space-",
            dir=parent,
        )
    ).resolve()


def execute_with_temporary_root(
    *,
    parent: Path | None,
    cleanup_on_failure: bool,
    action: Callable[[Path], None],
) -> None:
    root = create_verification_root(parent)
    try:
        action(root)
    except Exception as error:
        if cleanup_on_failure:
            shutil.rmtree(root, ignore_errors=True)
            raise
        raise VerificationError(
            f"{error}\nTemporary verification state preserved at: {root}"
        ) from error
    else:
        shutil.rmtree(root)


def isolated_environment(root: Path) -> dict[str, str]:
    application_data_root = root / "application data"
    application_data_directory = application_data_root / "MemoriaNote"
    temporary_directory = root / "temporary files"
    dotnet_home = root / "dotnet home"
    dotnet_root = root / "unavailable dotnet runtime"
    user_home = root / "user home"
    for directory in (
        application_data_root,
        temporary_directory,
        dotnet_home,
        dotnet_root,
        user_home,
    ):
        directory.mkdir(parents=True)

    environment = os.environ.copy()
    environment.update(
        {
            "APPDATA": str(application_data_root),
            "XDG_CONFIG_HOME": str(application_data_root),
            "MEMORIA_NOTE_APPLICATION_DATA_DIRECTORY": str(
                application_data_directory
            ),
            "DOTNET_CLI_HOME": str(dotnet_home),
            "DOTNET_ROOT": str(dotnet_root),
            "DOTNET_ROOT_X64": str(dotnet_root),
            "DOTNET_MULTILEVEL_LOOKUP": "0",
            "DOTNET_CLI_TELEMETRY_OPTOUT": "1",
            "DOTNET_NOLOGO": "1",
            "TMPDIR": str(temporary_directory),
            "TMP": str(temporary_directory),
            "TEMP": str(temporary_directory),
            "HOME": str(user_home),
            "USERPROFILE": str(user_home),
        }
    )
    environment.pop("EDITOR", None)
    environment.pop("VISUAL", None)
    return environment


def run_command(
    *,
    executable: Path,
    arguments: Sequence[str],
    working_directory: Path,
    environment: dict[str, str],
    timeout_seconds: float,
    standard_input: bytes | None = None,
) -> CommandResult:
    command = (str(executable), *arguments)
    try:
        completed = subprocess.run(
            command,
            cwd=working_directory,
            env=environment,
            check=False,
            capture_output=True,
            input=standard_input,
            timeout=timeout_seconds,
        )
    except subprocess.TimeoutExpired as error:
        raise VerificationError(
            format_command_failure(
                command,
                f"timed out after {timeout_seconds:g} seconds",
                error.stdout or b"",
                error.stderr or b"",
            )
        ) from error
    except OSError as error:
        raise VerificationError(
            f"unable to start command {format_command(command)}: {error}"
        ) from error
    return CommandResult(
        arguments=command,
        exit_code=completed.returncode,
        standard_output=completed.stdout,
        standard_error=completed.stderr,
    )


def format_command(arguments: Sequence[str]) -> str:
    return subprocess.list2cmdline(list(arguments))


def format_command_failure(
    arguments: Sequence[str],
    problem: str,
    standard_output: bytes,
    standard_error: bytes,
) -> str:
    return (
        f"command {problem}: {format_command(arguments)}\n"
        f"stdout ({len(standard_output)} bytes):\n"
        f"{decode_for_diagnostic(standard_output)}\n"
        f"stderr ({len(standard_error)} bytes):\n"
        f"{decode_for_diagnostic(standard_error)}"
    )


def decode_for_diagnostic(value: bytes) -> str:
    return value.decode("utf-8", errors="backslashreplace")


def decode_utf8(value: bytes, stream: str, result: CommandResult) -> str:
    try:
        return value.decode("utf-8", errors="strict")
    except UnicodeDecodeError as error:
        raise VerificationError(
            format_command_failure(
                result.arguments,
                f"wrote invalid UTF-8 to {stream}",
                result.standard_output,
                result.standard_error,
            )
        ) from error


def require_exit_code(result: CommandResult, expected: int) -> None:
    if result.exit_code != expected:
        raise VerificationError(
            format_command_failure(
                result.arguments,
                f"returned exit code {result.exit_code}; expected {expected}",
                result.standard_output,
                result.standard_error,
            )
        )


def require_empty_stderr(result: CommandResult) -> None:
    if result.standard_error:
        raise VerificationError(
            format_command_failure(
                result.arguments,
                "wrote unexpected standard error",
                result.standard_output,
                result.standard_error,
            )
        )


def require_contains(result: CommandResult, value: str, stream: str = "stdout") -> None:
    raw = result.standard_output if stream == "stdout" else result.standard_error
    text = decode_utf8(raw, stream, result)
    if value not in text:
        raise VerificationError(
            format_command_failure(
                result.arguments,
                f"did not write {value!r} to {stream}",
                result.standard_output,
                result.standard_error,
            )
        )


def require_not_contains(
    result: CommandResult,
    value: str,
    stream: str = "stdout",
) -> None:
    raw = result.standard_output if stream == "stdout" else result.standard_error
    text = decode_utf8(raw, stream, result)
    if value in text:
        raise VerificationError(
            format_command_failure(
                result.arguments,
                f"unexpectedly wrote {value!r} to {stream}",
                result.standard_output,
                result.standard_error,
            )
        )


def decode_completion_field(value: bytes) -> str:
    decoded = bytearray()
    index = 0
    unreserved = b"ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-._~"
    uppercase_hex = b"0123456789ABCDEF"
    while index < len(value):
        current = value[index]
        if current == ord("%"):
            if (
                index + 2 >= len(value)
                or value[index + 1] not in uppercase_hex
                or value[index + 2] not in uppercase_hex
            ):
                raise VerificationError("completion response used invalid percent encoding")
            decoded.append(int(value[index + 1 : index + 3], 16))
            index += 3
            continue
        if current not in unreserved:
            raise VerificationError("completion response left a reserved byte unencoded")
        decoded.append(current)
        index += 1
    try:
        return decoded.decode("utf-8", errors="strict")
    except UnicodeDecodeError as error:
        raise VerificationError(
            "completion response contained invalid UTF-8"
        ) from error


def require_completion_response(
    result: CommandResult,
) -> list[tuple[str, str, str, str]]:
    require_exit_code(result, 0)
    require_empty_stderr(result)
    output = result.standard_output
    if (
        len(output) > 262144
        or output.startswith(b"\xef\xbb\xbf")
        or b"\r" in output
        or not output.endswith(b"\n")
    ):
        raise VerificationError(
            format_command_failure(
                result.arguments,
                "violated the completion framing contract",
                result.standard_output,
                result.standard_error,
            )
        )
    lines = output.splitlines()
    if not lines or lines[0] != b"mn-completion-candidates\t1":
        raise VerificationError("completion response header was missing or invalid")
    if len(lines) < 2 or not lines[-1].startswith(b"end\t"):
        raise VerificationError("completion response terminal record was missing")

    records: list[tuple[str, str, str, str]] = []
    for line in lines[1:-1]:
        fields = line.split(b"\t")
        if len(fields) != 5 or fields[0] != b"candidate":
            raise VerificationError("completion response candidate record was invalid")
        try:
            kind = fields[1].decode("ascii", errors="strict")
        except UnicodeDecodeError as error:
            raise VerificationError("completion candidate kind was not ASCII") from error
        if kind not in {
            "notebook",
            "page-name",
            "page-name-pattern",
            "page-id",
            "tag-label",
            "tag-pattern",
        }:
            raise VerificationError(f"completion candidate kind was unknown: {kind}")
        records.append(
            (
                kind,
                decode_completion_field(fields[2]),
                decode_completion_field(fields[3]),
                decode_completion_field(fields[4]),
            )
        )

    terminal = lines[-1].split(b"\t")
    expected_count = str(len(records)).encode("ascii")
    if terminal != [b"end", expected_count] or len(records) > 100:
        raise VerificationError("completion response terminal count was invalid")
    return records


def decode_powershell_completion_text(value: str) -> str:
    if not value.startswith("'"):
        if "'" in value:
            raise VerificationError(
                "PowerShell completion text contained an unquoted single quote"
            )
        return value
    if len(value) < 2 or not value.endswith("'"):
        raise VerificationError("PowerShell completion text used an incomplete quote")

    decoded: list[str] = []
    index = 1
    end = len(value) - 1
    while index < end:
        character = value[index]
        if character != "'":
            decoded.append(character)
            index += 1
            continue
        if index + 1 >= end or value[index + 1] != "'":
            raise VerificationError(
                "PowerShell completion text used an invalid quoted literal"
            )
        decoded.append("'")
        index += 2
    return "".join(decoded)


def require_cross_shell_completion_conformance(
    *,
    scenario: CrossShellCompletionScenario,
    provider_candidates: Sequence[tuple[str, str, str, str]],
    zsh_candidates: Sequence[ZshCompletionCandidate],
    powershell_candidates: Sequence[dict[str, object]],
) -> None:
    if not provider_candidates:
        raise VerificationError(
            f"cross-shell scenario {scenario.label!r} returned no provider candidates"
        )
    unexpected_kinds = sorted(
        {
            kind
            for kind, _, _, _ in provider_candidates
            if kind != scenario.candidate_kind
        }
    )
    if unexpected_kinds:
        raise VerificationError(
            f"cross-shell scenario {scenario.label!r} returned unexpected "
            f"provider kinds: {', '.join(unexpected_kinds)}"
        )

    expected_zsh = [
        ZshCompletionCandidate(
            value,
            display if not description else f"{display} -- {description}",
        )
        for _, value, display, description in provider_candidates
    ]
    if list(zsh_candidates) != expected_zsh:
        raise VerificationError(
            f"zsh completion did not preserve provider candidate semantics "
            f"and order for {scenario.label!r}: expected {expected_zsh!r}; "
            f"received {list(zsh_candidates)!r}"
        )

    normalized_powershell: list[tuple[str, str, str, str]] = []
    for candidate in powershell_candidates:
        completion_text = candidate.get("completionText")
        display = candidate.get("listItemText")
        result_type = candidate.get("resultType")
        tool_tip = candidate.get("toolTip")
        if not all(
            isinstance(value, str)
            for value in (completion_text, display, result_type, tool_tip)
        ):
            raise VerificationError(
                f"PowerShell completion returned an invalid candidate for "
                f"{scenario.label!r}"
            )
        if result_type != "ParameterValue":
            continue
        normalized_powershell.append(
            (
                decode_powershell_completion_text(completion_text),
                display,
                tool_tip,
                result_type,
            )
        )

    expected_powershell = [
        (
            value,
            display,
            description if description else display,
            "ParameterValue",
        )
        for _, value, display, description in provider_candidates
    ]
    if normalized_powershell != expected_powershell:
        raise VerificationError(
            f"PowerShell completion did not preserve provider candidate semantics "
            f"and order for {scenario.label!r}: expected "
            f"{expected_powershell!r}; received {normalized_powershell!r}"
        )


def require_powershell_completion_script(
    result: CommandResult,
    expected_deadline: int | None,
) -> bytes:
    require_exit_code(result, 0)
    require_empty_stderr(result)
    output = result.standard_output
    prefix = b"# Generated by `mn completion powershell`. Do not edit.\n"
    if (
        not output
        or output.startswith(b"\xef\xbb\xbf")
        or b"\r" in output
        or not output.startswith(prefix)
        or not output.endswith(b"}\n")
    ):
        raise VerificationError(
            format_command_failure(
                result.arguments,
                "violated the PowerShell completion text contract",
                result.standard_output,
                result.standard_error,
            )
        )
    for fragment in (
        b"$PSVersionTable.PSVersion -ge [version]'7.6'",
        b"Register-ArgumentCompleter `\n",
        b"        -Native `\n",
        b"[System.Management.Automation.CompletionCompleters]::CompleteFilename",
        b"[System.Management.Automation.CompletionCompleters]::CompleteCommand",
        b"mn-completion-candidates`t1",
    ):
        if fragment not in output:
            raise VerificationError(
                "PowerShell completion script omitted a required adapter contract"
            )
    value = b"$null" if expected_deadline is None else str(expected_deadline).encode("ascii")
    assignment = b"$__mnCompletionQueryDeadline = " + value + b"\n"
    if output.count(assignment) != 1:
        raise VerificationError(
            "PowerShell completion script did not emit the expected deadline once"
        )
    return output


def snapshot_paths(paths: Sequence[Path]) -> dict[str, tuple[object, ...]]:
    snapshot: dict[str, tuple[object, ...]] = {}
    for root_index, root in enumerate(paths):
        root_key = f"{root_index}:."
        if not root.exists():
            snapshot[root_key] = ("missing",)
            continue
        candidates = [root, *sorted(root.rglob("*"))]
        for path in candidates:
            relative = "." if path == root else path.relative_to(root).as_posix()
            key = f"{root_index}:{relative}"
            metadata = path.lstat()
            mode = stat.S_IMODE(metadata.st_mode)
            if path.is_symlink():
                snapshot[key] = ("symlink", mode, os.readlink(path))
            elif path.is_dir():
                snapshot[key] = ("directory", mode)
            elif path.is_file():
                digest = hashlib.sha256(path.read_bytes()).hexdigest()
                snapshot[key] = ("file", mode, metadata.st_size, digest)
            else:
                snapshot[key] = ("other", mode)
    return snapshot


def run_zsh_completion_smoke(
    *,
    executable: Path,
    completion_script: bytes,
    explicit_deadline_completion_script: bytes,
    workspace: Path,
    environment: dict[str, str],
    root: Path,
    timeout_seconds: float,
) -> dict[str, list[ZshCompletionCandidate]]:
    search_path = str(executable.parent) + os.pathsep + environment.get("PATH", "")
    zsh_path = shutil.which("zsh", path=search_path)
    if zsh_path is None:
        raise VerificationError("zsh is required for linux-x64 artifact verification")

    completion_directory = root / "zsh completion"
    completion_directory.mkdir()
    completion_path = completion_directory / "_mn"
    completion_path.write_bytes(completion_script)
    explicit_completion_directory = root / "zsh explicit completion"
    explicit_completion_directory.mkdir()
    explicit_completion_path = explicit_completion_directory / "_mn"
    explicit_completion_path.write_bytes(explicit_deadline_completion_script)

    failure_provider_directory = root / "zsh failure provider"
    failure_provider_directory.mkdir()
    failure_provider_path = failure_provider_directory / "mn"
    failure_provider_path.write_text(
        """#!/bin/sh
case "$MN_ARTIFACT_PROVIDER_MODE" in
  malformed)
    printf 'mn-completion-candidates\\t2\\nend\\t0\\n'
    ;;
  record)
    : > "$MN_ARTIFACT_PROVIDER_ARGUMENTS"
    for argument in "$@"; do
      printf '%s\\n' "$argument" >> "$MN_ARTIFACT_PROVIDER_ARGUMENTS"
    done
    printf 'mn-completion-candidates\\t1\\nend\\t0\\n'
    ;;
  *)
    exit 7
    ;;
esac
""",
        encoding="utf-8",
        newline="\n",
    )
    failure_provider_path.chmod(0o755)

    driver_path = completion_directory / "driver.zsh"
    driver_path.write_text(
        """fpath=("$MN_ARTIFACT_COMPLETION_DIRECTORY" $fpath)
autoload -Uz _mn

_arguments() {
  case ${funcstack[2]} in
    _mn)
      state=arguments
      line=($MN_ARTIFACT_COMMAND)
      ;;
    _mn_tags)
      state=arguments
      line=($MN_ARTIFACT_TAG_COMMAND)
      ;;
    _mn_notebooks)
      state=arguments
      line=($MN_ARTIFACT_NOTEBOOK_COMMAND)
      ;;
    _mn_use|_mn_ls|_mn_find|_mn_edit|_mn_new|_mn_rename|_mn_delete|\
    _mn_put|_mn_get|_mn_tags_list|_mn_tags_show|_mn_tags_add|\
    _mn_tags_remove|_mn_tags_replace|_mn_tags_clear|_mn_cat)
      state=mn_dynamic
      ;;
  esac
  if [[ $MN_ARTIFACT_RECORD_SPECS = yes ]]; then
    local specification
    for specification in "$@"; do
      print -r -- $'spec\t'"${funcstack[2]}"$'\t'"$specification"
    done
  fi
}

_describe() {
  return 0
}

compadd() {
  local group explanation display_name
  local -a values displays
  while (( $# )); do
    case $1 in
      -V)
        group=$2
        shift 2
        ;;
      -d)
        display_name=$2
        shift 2
        ;;
      -X)
        explanation=$2
        shift 2
        ;;
      --)
        shift
        values=(\"$@\")
        break
        ;;
      *)
        shift
        ;;
    esac
  done
  displays=(\"${(@P)display_name}\")
  print -r -- $'group\\t'\"$group\"
  print -r -- $'explanation\\t'\"$explanation\"
  local -i index
  for (( index = 1; index <= ${#values}; index++ )); do
    print -r -- $'candidate\\t'\"$values[index]\"$'\\t'\"$displays[index]\"
  done
}

mn() {
  print -r -- function-called
  return 99
}

local current=$1
shift
words=(\"$@\")
CURRENT=$current
_mn
print -r -- $'status\\t'\"$?\"
""",
        encoding="utf-8",
        newline="\n",
    )

    unsafe_page_name = "Other $x 'quote' [draft]* 日本"
    scenarios = (
        (
            ("mn", "use", ""),
            ("group\tnotebooks", "candidate\tartifact notebook 日本語.mnote\t"),
        ),
        (
            ("mn", "ls", ""),
            ("group\tpages", "candidate\tPage 日本語\tPage 日本語 -- "),
        ),
        (
            ("mn", "ls", "--tag", ""),
            ("group\ttags", "candidate\tactive\tactive"),
        ),
        (
            ("mn", "cat", "--id", ""),
            ("group\tpage IDs", " -- Page 日本語"),
        ),
        (
            ("mn", "find", "body", "--name", ""),
            ("group\tpages", "candidate\tPage 日本語\tPage 日本語 -- "),
        ),
        (
            ("mn", "edit", "Other"),
            (
                "group\tpages",
                f"candidate\t{unsafe_page_name}\t{unsafe_page_name} -- ",
            ),
        ),
        (
            ("mn", "new", "draft", "--tag", "rev"),
            ("group\ttags", "candidate\treview\treview"),
        ),
        (
            ("mn", "rename", "Page"),
            ("group\tpages", "candidate\tPage 日本語\tPage 日本語 -- "),
        ),
        (
            ("mn", "rename", "Page 日本語", "replacement"),
            ("status\t1",),
        ),
        (
            ("mn", "delete", "--id", ""),
            ("group\tpage IDs", " -- Page 日本語"),
        ),
        (
            ("mn", "put", "input.txt", "--tag", "co"),
            ("group\ttags", "candidate\tcommon\tcommon"),
        ),
        (
            ("mn", "get", "Page"),
            ("group\tpages", "candidate\tPage 日本語\tPage 日本語 -- "),
        ),
        (
            ("mn", "tags", "list", "act"),
            ("group\ttags", "candidate\tactive\tactive"),
        ),
        (
            ("mn", "tags", "show", "Page"),
            ("group\tpages", "candidate\tPage 日本語\tPage 日本語 -- "),
        ),
        (
            ("mn", "tags", "add", "Page 日本語", "--tag", "rev"),
            ("group\ttags", "candidate\treview\treview"),
        ),
        (
            ("mn", "tags", "remove", "Page 日本語", "--tag", "act"),
            ("group\ttags", "candidate\tactive\tactive"),
        ),
        (
            ("mn", "tags", "replace", "Page 日本語", "--tag", "co"),
            ("group\ttags", "candidate\tcommon\tcommon"),
        ),
        (
            ("mn", "tags", "clear", "Page"),
            ("group\tpages", "candidate\tPage 日本語\tPage 日本語 -- "),
        ),
        (
            ("mn", "tags", "add", "--tag", "rev"),
            ("status\t1",),
        ),
        (
            ("mn", "cat", "--notebook", "corrupt", ""),
            ("status\t1",),
        ),
    ) + tuple(
        (scenario.tokens, ("candidate\t",))
        for scenario in CROSS_SHELL_COMPLETION_SCENARIOS
    )
    cross_shell_labels = {
        scenario.tokens: scenario.label
        for scenario in CROSS_SHELL_COMPLETION_SCENARIOS
    }
    cross_shell_candidates: dict[str, list[ZshCompletionCandidate]] = {}
    for tokens, expected_fragments in scenarios:
        scenario_environment = environment.copy()
        scenario_environment["PATH"] = search_path
        scenario_environment["MN_ARTIFACT_COMPLETION_DIRECTORY"] = str(
            explicit_completion_directory
        )
        scenario_environment["MN_ARTIFACT_COMMAND"] = tokens[1]
        if tokens[1] == "tags":
            scenario_environment["MN_ARTIFACT_TAG_COMMAND"] = tokens[2]
        if tokens[1] == "notebooks":
            scenario_environment["MN_ARTIFACT_NOTEBOOK_COMMAND"] = tokens[2]
        result = run_command(
            executable=Path(zsh_path),
            arguments=("-f", str(driver_path), str(len(tokens)), *tokens),
            working_directory=workspace,
            environment=scenario_environment,
            timeout_seconds=timeout_seconds,
        )
        require_exit_code(result, 0)
        require_empty_stderr(result)
        require_not_contains(result, "function-called")
        for fragment in expected_fragments:
            require_contains(result, fragment)
        cross_shell_label = cross_shell_labels.get(tokens)
        if cross_shell_label is not None:
            candidates: list[ZshCompletionCandidate] = []
            output = decode_utf8(result.standard_output, "stdout", result)
            for line in output.splitlines():
                if not line.startswith("candidate\t"):
                    continue
                fields = line.split("\t", 2)
                if len(fields) != 3:
                    raise VerificationError(
                        f"zsh completion returned an invalid candidate for "
                        f"{cross_shell_label!r}"
                    )
                candidates.append(ZshCompletionCandidate(fields[1], fields[2]))
            cross_shell_candidates[cross_shell_label] = candidates

    unavailable_provider_directory = root / "empty provider path"
    unavailable_provider_directory.mkdir()
    failure_scenarios = (
        (unavailable_provider_directory, None),
        (failure_provider_directory, "malformed"),
        (failure_provider_directory, "nonzero"),
    )
    for provider_path, provider_mode in failure_scenarios:
        scenario_environment = environment.copy()
        scenario_environment["PATH"] = str(provider_path)
        scenario_environment["MN_ARTIFACT_COMPLETION_DIRECTORY"] = str(
            completion_directory
        )
        scenario_environment["MN_ARTIFACT_COMMAND"] = "use"
        scenario_environment["MN_ARTIFACT_RECORD_SPECS"] = "yes"
        if provider_mode is not None:
            scenario_environment["MN_ARTIFACT_PROVIDER_MODE"] = provider_mode
        result = run_command(
            executable=Path(zsh_path),
            arguments=("-f", str(driver_path), "3", "mn", "use", ""),
            working_directory=workspace,
            environment=scenario_environment,
            timeout_seconds=timeout_seconds,
        )
        require_exit_code(result, 0)
        require_empty_stderr(result)
        require_contains(result, "spec\t_mn_use\t1:notebook:->mn_dynamic")
        require_contains(result, "status\t1")
        require_not_contains(result, "function-called")

    provider_arguments_path = root / "explicit deadline provider arguments.txt"
    explicit_environment = environment.copy()
    explicit_environment["PATH"] = str(failure_provider_directory)
    explicit_environment["MN_ARTIFACT_COMPLETION_DIRECTORY"] = str(
        explicit_completion_directory
    )
    explicit_environment["MN_ARTIFACT_COMMAND"] = "use"
    explicit_environment["MN_ARTIFACT_PROVIDER_MODE"] = "record"
    explicit_environment["MN_ARTIFACT_PROVIDER_ARGUMENTS"] = str(
        provider_arguments_path
    )
    explicit_result = run_command(
        executable=Path(zsh_path),
        arguments=("-f", str(driver_path), "3", "mn", "use", ""),
        working_directory=workspace,
        environment=explicit_environment,
        timeout_seconds=timeout_seconds,
    )
    require_exit_code(explicit_result, 0)
    require_empty_stderr(explicit_result)
    require_contains(explicit_result, "status\t1")
    explicit_arguments = provider_arguments_path.read_text(
        encoding="utf-8"
    ).splitlines()
    deadline_indexes = [
        index
        for index, argument in enumerate(explicit_arguments)
        if argument == "--query-deadline-ms"
    ]
    expected_deadline = str(COMPLETION_INTEGRATION_DEADLINE_MILLISECONDS)
    if deadline_indexes != [4] or explicit_arguments[5:6] != [expected_deadline]:
        raise VerificationError(
            "actual zsh did not pass the explicit "
            f"{expected_deadline} ms provider deadline exactly once"
        )
    return cross_shell_candidates


def run_powershell_completion_smoke(
    *,
    executable: Path,
    completion_script: bytes,
    explicit_deadline_completion_script: bytes,
    workspace: Path,
    environment: dict[str, str],
    root: Path,
    timeout_seconds: float,
) -> dict[str, list[dict[str, object]]]:
    search_path = str(executable.parent) + os.pathsep + environment.get("PATH", "")
    pwsh_path = shutil.which("pwsh", path=search_path)
    if pwsh_path is None:
        raise VerificationError(
            "pwsh 7.6 or later is required for PowerShell artifact verification"
        )

    shell_environment = environment.copy()
    shell_environment["PATH"] = search_path
    version = run_command(
        executable=Path(pwsh_path),
        arguments=(
            "-NoLogo",
            "-NoProfile",
            "-NonInteractive",
            "-Command",
            "$v=$PSVersionTable.PSVersion; "
            "[Console]::Out.Write(('{0}.{1}.{2}' -f "
            "$v.Major,$v.Minor,$v.Patch))",
        ),
        working_directory=workspace,
        environment=shell_environment,
        timeout_seconds=timeout_seconds,
    )
    require_exit_code(version, 0)
    require_empty_stderr(version)
    try:
        version_components = tuple(
            int(component) for component in version.standard_output.decode("ascii").split(".")
        )
    except (UnicodeDecodeError, ValueError) as error:
        raise VerificationError("pwsh reported an invalid version") from error
    if len(version_components) != 3 or version_components < (7, 6, 0):
        raise VerificationError(
            "pwsh 7.6 or later is required; found "
            + version.standard_output.decode("ascii", errors="replace")
        )

    completion_directory = root / "PowerShell completion"
    completion_directory.mkdir()
    completion_path = completion_directory / "mn-completion.ps1"
    completion_path.write_bytes(completion_script)
    explicit_completion_path = completion_directory / "mn-completion-explicit.ps1"
    explicit_completion_path.write_bytes(explicit_deadline_completion_script)
    driver_path = completion_directory / "driver.ps1"
    driver_path.write_text(
        """$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion -lt [version]'7.6') {
    throw 'PowerShell 7.6 or later is required.'
}
function global:mn { throw 'function-called' }
for ($index = 0; $index -lt [int]$env:MN_ARTIFACT_SOURCE_COUNT; $index++) {
    . $env:MN_ARTIFACT_COMPLETION_SCRIPT
}
$scenarios = @($env:MN_ARTIFACT_SCENARIOS | ConvertFrom-Json)
foreach ($scenario in $scenarios) {
    $inputText = [string]$scenario.Input
    $completion = TabExpansion2 -inputScript $inputText -cursorColumn $inputText.Length
    $matches = @($completion.CompletionMatches | ForEach-Object {
        [ordered]@{
            completionText = [string]$_.CompletionText
            listItemText = [string]$_.ListItemText
            resultType = [string]$_.ResultType
            toolTip = [string]$_.ToolTip
        }
    })
    [ordered]@{
        label = [string]$scenario.Label
        matches = $matches
    } | ConvertTo-Json -Depth 4 -Compress -EscapeHandling EscapeNonAscii
}
""",
        encoding="utf-8",
        newline="\n",
    )

    scenarios = (
        {"Label": "root", "Input": "mn co"},
        {"Label": "fixed", "Input": "mn ls --sort u"},
        {"Label": "notebook", "Input": "mn use art"},
        {"Label": "tag", "Input": "mn ls --tag act"},
        {"Label": "tagged-page", "Input": "mn ls --tag active Pa"},
        {"Label": "page-id", "Input": "mn cat --id "},
        {"Label": "file", "Input": "mn notebooks check cor"},
        {"Label": "executable", "Input": "mn new draft --editor pws"},
    ) + tuple(
        {
            "Label": scenario.label,
            "Input": scenario.powershell_input,
        }
        for scenario in CROSS_SHELL_COMPLETION_SCENARIOS
    )

    def invoke_driver(
        script_path: Path,
        scenario_values: Sequence[dict[str, str]],
        *,
        source_count: int,
        path: str,
    ) -> list[dict[str, object]]:
        driver_environment = environment.copy()
        driver_environment["PATH"] = path
        driver_environment["MN_ARTIFACT_COMPLETION_SCRIPT"] = str(script_path)
        driver_environment["MN_ARTIFACT_SOURCE_COUNT"] = str(source_count)
        driver_environment["MN_ARTIFACT_SCENARIOS"] = json.dumps(
            scenario_values,
            ensure_ascii=False,
            separators=(",", ":"),
        )
        result = run_command(
            executable=Path(pwsh_path),
            arguments=(
                "-NoLogo",
                "-NoProfile",
                "-NonInteractive",
                "-File",
                str(driver_path),
            ),
            working_directory=workspace,
            environment=driver_environment,
            timeout_seconds=timeout_seconds,
        )
        require_exit_code(result, 0)
        require_empty_stderr(result)
        records: list[dict[str, object]] = []
        try:
            for line in result.standard_output.decode("utf-8", errors="strict").splitlines():
                record = json.loads(line)
                if not isinstance(record, dict):
                    raise ValueError("record root is not an object")
                records.append(record)
        except (UnicodeDecodeError, json.JSONDecodeError, ValueError) as error:
            raise VerificationError(
                format_command_failure(
                    result.arguments,
                    f"PowerShell completion driver wrote invalid JSON: {error}",
                    result.standard_output,
                    result.standard_error,
                )
            ) from error
        return records

    records = invoke_driver(
        explicit_completion_path,
        scenarios,
        source_count=2,
        path=search_path,
    )
    by_label = {str(record.get("label")): record.get("matches") for record in records}
    if set(by_label) != {str(scenario["Label"]) for scenario in scenarios}:
        raise VerificationError("PowerShell completion driver omitted a scenario")

    def matches(label: str) -> list[dict[str, object]]:
        value = by_label[label]
        if not isinstance(value, list) or not all(
            isinstance(match, dict) for match in value
        ):
            raise VerificationError(
                f"PowerShell completion scenario {label!r} returned invalid matches"
            )
        return value

    expectations = (
        ("root", "completionText", "completion"),
        ("fixed", "completionText", "updated"),
        ("notebook", "listItemText", "artifact notebook 日本語.mnote"),
        ("tag", "listItemText", "active"),
        ("tagged-page", "listItemText", "Page 日本語"),
    )
    for label, field, expected in expectations:
        if not any(match.get(field) == expected for match in matches(label)):
            raise VerificationError(
                f"PowerShell completion scenario {label!r} omitted {expected!r}"
            )
    if not any(
        "Page 日本語" in str(match.get("toolTip", ""))
        for match in matches("page-id")
    ):
        raise VerificationError("PowerShell completion omitted the expected Page ID")
    if not any(
        "corrupt.mnote" in str(match.get("completionText", ""))
        for match in matches("file")
    ):
        raise VerificationError("PowerShell native file completion did not run")
    if not any(
        "pwsh" in str(match.get("completionText", "")).lower()
        for match in matches("executable")
    ):
        raise VerificationError("PowerShell application completion did not run")
    notebook_matches = [
        match
        for match in matches("notebook")
        if match.get("listItemText") == "artifact notebook 日本語.mnote"
    ]
    if len(notebook_matches) != 1:
        raise VerificationError(
            "repeated PowerShell dot-source duplicated the notebook candidate"
        )

    explicit_records = invoke_driver(
        explicit_completion_path,
        ({"Label": "notebook", "Input": "mn use art"},),
        source_count=1,
        path=search_path,
    )
    explicit_matches = explicit_records[0].get("matches") if explicit_records else None
    if not isinstance(explicit_matches, list) or not any(
        isinstance(match, dict)
        and match.get("listItemText") == "artifact notebook 日本語.mnote"
        for match in explicit_matches
    ):
        raise VerificationError(
            "explicit-deadline PowerShell script did not return the notebook candidate"
        )

    empty_provider_directory = root / "PowerShell empty provider path"
    empty_provider_directory.mkdir()
    fallback_records = invoke_driver(
        completion_path,
        ({"Label": "fallback", "Input": "mn use cor"},),
        source_count=1,
        path=str(empty_provider_directory),
    )
    fallback_matches = fallback_records[0].get("matches") if fallback_records else None
    if not isinstance(fallback_matches, list) or not any(
        isinstance(match, dict)
        and "corrupt.mnote" in str(match.get("completionText", ""))
        for match in fallback_matches
    ):
        raise VerificationError(
            "PowerShell zero-result completion did not retain filesystem fallback"
        )
    return {
        scenario.label: matches(scenario.label)
        for scenario in CROSS_SHELL_COMPLETION_SCENARIOS
    }


def require_file_bytes(path: Path, expected: bytes, purpose: str) -> None:
    try:
        actual = path.read_bytes()
    except OSError as error:
        raise VerificationError(f"{purpose} could not be read from {path}: {error}") from error
    if actual != expected:
        raise VerificationError(
            f"{purpose} at {path} did not contain the expected bytes"
        )


def require_api_document(
    result: CommandResult,
    operation: str,
    *,
    outcome: str = "success",
) -> dict[str, object]:
    require_empty_stderr(result)
    if (
        result.standard_output.startswith(b"\xef\xbb\xbf")
        or b"\r" in result.standard_output
        or not result.standard_output.endswith(b"\n")
        or result.standard_output.count(b"\n") != 1
    ):
        raise VerificationError(
            format_command_failure(
                result.arguments,
                "violated the API v1 single-document framing contract",
                result.standard_output,
                result.standard_error,
            )
        )
    try:
        document = json.loads(result.standard_output)
    except (UnicodeDecodeError, json.JSONDecodeError) as error:
        raise VerificationError(
            format_command_failure(
                result.arguments,
                f"did not write one valid UTF-8 JSON document: {error}",
                result.standard_output,
                result.standard_error,
            )
        ) from error
    if not isinstance(document, dict):
        raise VerificationError("API v1 response root must be an object")
    expected = {
        "format": "memorianote.cli-api",
        "version": 1,
        "operation": operation,
        "outcome": outcome,
        "exitStatus": result.exit_code,
    }
    actual = {key: document.get(key) for key in expected}
    if actual != expected or not isinstance(document.get("warnings"), list):
        raise VerificationError(
            format_command_failure(
                result.arguments,
                f"wrote an invalid API v1 envelope {actual!r}; expected {expected!r}",
                result.standard_output,
                result.standard_error,
            )
        )
    return document


def require_api_stream(
    result: CommandResult,
    operation: str,
) -> tuple[list[dict[str, object]], dict[str, object]]:
    require_empty_stderr(result)
    if (
        result.standard_output.startswith(b"\xef\xbb\xbf")
        or b"\r" in result.standard_output
        or not result.standard_output.endswith(b"\n")
    ):
        raise VerificationError(
            format_command_failure(
                result.arguments,
                "violated the API v1 NDJSON framing contract",
                result.standard_output,
                result.standard_error,
            )
        )
    records: list[dict[str, object]] = []
    try:
        for raw_line in result.standard_output.splitlines():
            record = json.loads(raw_line)
            if not isinstance(record, dict):
                raise ValueError("record root is not an object")
            records.append(record)
    except (UnicodeDecodeError, json.JSONDecodeError, ValueError) as error:
        raise VerificationError(
            format_command_failure(
                result.arguments,
                f"did not write valid UTF-8 NDJSON: {error}",
                result.standard_output,
                result.standard_error,
            )
        ) from error
    if not records or records[-1].get("record") != "result":
        raise VerificationError("API v1 stream is missing its terminal result")
    items = records[:-1]
    terminal = records[-1]
    for sequence, item in enumerate(items, start=1):
        expected_item = {
            "format": "memorianote.cli-api-stream",
            "version": 1,
            "operation": operation,
            "record": "item",
            "sequence": sequence,
        }
        if {key: item.get(key) for key in expected_item} != expected_item:
            raise VerificationError("API v1 stream item envelope or sequence is invalid")
    expected_terminal = {
        "format": "memorianote.cli-api-stream",
        "version": 1,
        "operation": operation,
        "record": "result",
        "outcome": "success",
        "exitStatus": result.exit_code,
        "emittedCount": len(items),
    }
    if {key: terminal.get(key) for key in expected_terminal} != expected_terminal:
        raise VerificationError("API v1 stream terminal envelope or count is invalid")
    return items, terminal


def run_artifact_smoke(
    executable: Path,
    rid: str,
    deployment_kind: str,
    expected_version: str,
    root: Path,
    timeout_seconds: float,
) -> None:
    validate_published_layout(executable, rid, deployment_kind)
    workspace = root / "workspace 日本語 space"
    api_workspace = root / "api workspace 日本語 space"
    restore_workspace = root / "restored workspace 日本語"
    stream_restore_workspace = root / "stream restored workspace 日本語"
    workspace.mkdir(parents=True)
    api_workspace.mkdir(parents=True)
    restore_workspace.mkdir(parents=True)
    stream_restore_workspace.mkdir(parents=True)
    environment = isolated_environment(root)

    def invoke(
        *arguments: str,
        cwd: Path = workspace,
        standard_input: bytes | None = None,
    ) -> CommandResult:
        return run_command(
            executable=executable,
            arguments=arguments,
            working_directory=cwd,
            environment=environment,
            timeout_seconds=timeout_seconds,
            standard_input=standard_input,
        )

    version = invoke("--version")
    require_exit_code(version, 0)
    require_empty_stderr(version)
    expected_version_output = f"mn {expected_version}\n".encode("utf-8")
    if version.standard_output.replace(b"\r\n", b"\n") != expected_version_output:
        raise VerificationError(
            format_command_failure(
                version.arguments,
                f"did not report expected version {expected_version!r}",
                version.standard_output,
                version.standard_error,
            )
        )

    help_result = invoke("--help")
    require_exit_code(help_result, 0)
    require_empty_stderr(help_result)
    for text in (
        "Usage: mn",
        "create",
        "notebooks",
        "completion",
        "tags",
        "put",
        "get",
        "api",
    ):
        require_contains(help_result, text)
    require_not_contains(help_result, "candidates")

    completion_help = invoke("completion", "--help")
    require_exit_code(completion_help, 0)
    require_empty_stderr(completion_help)
    require_not_contains(completion_help, "candidates")
    require_contains(completion_help, "powershell")

    benchmark_help = invoke("notebooks", "benchmark", "--help")
    require_exit_code(benchmark_help, 0)
    require_empty_stderr(benchmark_help)
    require_contains(benchmark_help, "Usage: mn notebooks benchmark")
    require_contains(benchmark_help, "Press Ctrl+C to cancel")

    provider_help = invoke("completion", "candidates", "--help")
    require_exit_code(provider_help, 0)
    require_empty_stderr(provider_help)
    require_contains(provider_help, "--query-deadline-ms <milliseconds>")
    require_contains(provider_help, "default: 200")

    invalid = invoke("--artifact-smoke-invalid-option")
    require_exit_code(invalid, 2)
    if invalid.standard_output:
        raise VerificationError(
            format_command_failure(
                invalid.arguments,
                "wrote parser diagnostics to standard output",
                invalid.standard_output,
                invalid.standard_error,
            )
        )
    require_contains(invalid, "Error:", stream="stderr")

    completion = invoke("completion", "zsh")
    require_exit_code(completion, 0)
    require_empty_stderr(completion)
    if (
        completion.standard_output.startswith(b"\xef\xbb\xbf")
        or b"\r" in completion.standard_output
        or not completion.standard_output.startswith(b"#compdef mn\n")
        or not completion.standard_output.endswith(b"\n")
    ):
        raise VerificationError(
            format_command_failure(
                completion.arguments,
                "violated the UTF-8, BOM-free, LF completion contract",
                completion.standard_output,
                completion.standard_error,
            )
        )
    for text in (
        "--workspace",
        "notebooks",
        "completion",
        "_mn_tags",
        "_mn_put",
        "_mn_get",
        "--show-tags",
        "--strip-extension",
        "--append-txt",
        ":mode:(name updated created)",
        ":file:_files",
        ":directory:_mn_directories",
        "_mn_notebooks_benchmark",
        "--query-deadline-ms",
    ):
        require_contains(completion, text)
    provider_start = b"command mn completion candidates --protocol 1"
    provider_end = b"local provider_status=$?"
    provider_start_index = completion.standard_output.find(provider_start)
    provider_end_index = completion.standard_output.find(
        provider_end, provider_start_index
    )
    if provider_start_index < 0 or provider_end_index <= provider_start_index:
        raise VerificationError("completion provider invocation was not found")
    default_provider_invocation = completion.standard_output[
        provider_start_index:provider_end_index
    ]
    if b"--query-deadline-ms" in default_provider_invocation:
        raise VerificationError("default completion script overrode the provider deadline")

    explicit_deadline_completion_script: bytes | None = None
    integration_deadline = str(COMPLETION_INTEGRATION_DEADLINE_MILLISECONDS)
    for deadline in ("1", "200", "500", integration_deadline, "5000"):
        explicit_completion = invoke(
            "completion", "zsh", "--query-deadline-ms", deadline
        )
        require_exit_code(explicit_completion, 0)
        require_empty_stderr(explicit_completion)
        explicit_start = explicit_completion.standard_output.find(provider_start)
        explicit_end = explicit_completion.standard_output.find(
            provider_end, explicit_start
        )
        invocation = explicit_completion.standard_output[explicit_start:explicit_end]
        argument = f"--query-deadline-ms {deadline}".encode("ascii")
        if invocation.count(argument) != 1:
            raise VerificationError(
                f"explicit completion deadline {deadline} was not passed exactly once"
            )
        if deadline == integration_deadline:
            explicit_deadline_completion_script = explicit_completion.standard_output

    if explicit_deadline_completion_script is None:
        raise VerificationError("explicit completion deadline fixture was not generated")

    for deadline in ("0", "5001", "not-an-integer"):
        invalid_deadline = invoke(
            "completion", "zsh", "--query-deadline-ms", deadline
        )
        require_exit_code(invalid_deadline, 2)
        if invalid_deadline.standard_output:
            raise VerificationError("invalid completion deadline wrote a partial script")

    powershell_completion_result = invoke("completion", "powershell")
    powershell_completion_script = require_powershell_completion_script(
        powershell_completion_result,
        None,
    )
    explicit_powershell_completion_script: bytes | None = None
    for deadline in ("1", "200", "500", integration_deadline, "5000"):
        explicit_powershell_completion = invoke(
            "completion", "powershell", "--query-deadline-ms", deadline
        )
        script = require_powershell_completion_script(
            explicit_powershell_completion,
            int(deadline),
        )
        if deadline == integration_deadline:
            explicit_powershell_completion_script = script
    if explicit_powershell_completion_script is None:
        raise VerificationError(
            "explicit PowerShell completion deadline fixture was not generated"
        )
    for deadline in ("0", "5001", "not-an-integer"):
        invalid_deadline = invoke(
            "completion", "powershell", "--query-deadline-ms", deadline
        )
        require_exit_code(invalid_deadline, 2)
        if invalid_deadline.standard_output:
            raise VerificationError(
                "invalid PowerShell completion deadline wrote a partial script"
            )
    unsupported_alias = invoke("completion", "pwsh")
    require_exit_code(unsupported_alias, 2)
    if unsupported_alias.standard_output:
        raise VerificationError("unsupported pwsh alias wrote standard output")
    application_data = Path(
        environment["MEMORIA_NOTE_APPLICATION_DATA_DIRECTORY"]
    )
    if application_data.exists():
        raise VerificationError(
            "completion created application data before any stateful command: "
            f"{application_data}"
        )

    api_status = invoke(
        "api", "v1", "workspace.status", cwd=api_workspace
    )
    require_exit_code(api_status, 0)
    status_document = require_api_document(api_status, "workspace.status")
    status_data = status_document.get("data")
    if not isinstance(status_data, dict) or status_data.get("status") != "root":
        raise VerificationError("API v1 workspace.status did not report a root workspace")
    if application_data.exists():
        raise VerificationError("API v1 read created or read user application state")

    api_create_notebook = invoke(
        "api", "v1", "notebooks.create", "api-smoke", cwd=api_workspace
    )
    require_exit_code(api_create_notebook, 0)
    require_api_document(api_create_notebook, "notebooks.create")
    api_select_notebook = invoke(
        "api", "v1", "notebooks.select", "api-smoke", cwd=api_workspace
    )
    require_exit_code(api_select_notebook, 0)
    require_api_document(api_select_notebook, "notebooks.select")

    api_body = "API artifact body 日本語 😀\n".encode("utf-8")
    api_created = invoke(
        "api",
        "v1",
        "pages.create",
        "api-page",
        "--body-stdin",
        "--tag",
        "artifact",
        cwd=api_workspace,
        standard_input=api_body,
    )
    require_exit_code(api_created, 0)
    created_document = require_api_document(api_created, "pages.create")
    created_data = created_document.get("data")
    if not isinstance(created_data, dict):
        raise VerificationError("API v1 pages.create returned no data")
    page_id = created_data.get("pageId")
    revision = created_data.get("revision")
    if not isinstance(page_id, str) or revision != 1:
        raise VerificationError("API v1 pages.create returned invalid identity data")

    api_get = invoke(
        "api", "v1", "pages.get", "--id", page_id, cwd=api_workspace
    )
    require_exit_code(api_get, 0)
    get_document = require_api_document(api_get, "pages.get")
    get_data = get_document.get("data")
    if not isinstance(get_data, dict) or get_data.get("body") != api_body.decode("utf-8"):
        raise VerificationError("API v1 pages.get did not preserve the page body")

    updated_body = "Updated API artifact body 日本語\n".encode("utf-8")
    api_updated = invoke(
        "api",
        "v1",
        "pages.update",
        "--id",
        page_id,
        "--expected-revision",
        str(revision),
        "--body-stdin",
        cwd=api_workspace,
        standard_input=updated_body,
    )
    require_exit_code(api_updated, 0)
    updated_document = require_api_document(api_updated, "pages.update")
    updated_data = updated_document.get("data")
    if not isinstance(updated_data, dict) or updated_data.get("revision") != 2:
        raise VerificationError("API v1 pages.update did not advance the revision")

    api_tagged = invoke(
        "api",
        "v1",
        "tags.add",
        "--id",
        page_id,
        "--expected-revision",
        "2",
        "--tag",
        "verified",
        cwd=api_workspace,
    )
    require_exit_code(api_tagged, 0)
    tagged_document = require_api_document(api_tagged, "tags.add")
    tagged_data = tagged_document.get("data")
    if not isinstance(tagged_data, dict) or tagged_data.get("tags") != [
        "artifact",
        "verified",
    ]:
        raise VerificationError("API v1 tags.add returned an unexpected canonical tag set")

    api_found = invoke(
        "api",
        "v1",
        "pages.find",
        "Updated",
        "--stream",
        cwd=api_workspace,
    )
    require_exit_code(api_found, 0)
    found_items, found_terminal = require_api_stream(api_found, "pages.find")
    if len(found_items) != 1 or found_terminal.get("hasMore") is not False:
        raise VerificationError("API v1 pages.find stream returned an unexpected result")

    api_checked = invoke(
        "api",
        "v1",
        "notebooks.check",
        "api-smoke.mnote",
        cwd=api_workspace,
    )
    require_exit_code(api_checked, 0)
    checked_document = require_api_document(api_checked, "notebooks.check")
    checked_data = checked_document.get("data")
    if not isinstance(checked_data, dict) or checked_data.get("valid") is not True:
        raise VerificationError("API v1 notebooks.check did not return a valid report")

    unset_editor = invoke("config", "editor", "unset")
    require_exit_code(unset_editor, 0)
    require_empty_stderr(unset_editor)
    config_validate = invoke("config", "validate")
    require_exit_code(config_validate, 0)
    require_empty_stderr(config_validate)
    require_contains(config_validate, "Status: valid")
    config_show = invoke("config", "show")
    require_exit_code(config_show, 0)
    require_empty_stderr(config_show)
    require_contains(config_show, "Status: valid")
    require_contains(config_show, "Editor selection: unset")

    notebook_name = "artifact notebook 日本語.mnote"
    create = invoke("create", notebook_name)
    require_exit_code(create, 0)
    require_empty_stderr(create)
    notebook_path = workspace / notebook_name
    if not notebook_path.is_file():
        raise VerificationError(f"create did not produce notebook: {notebook_path}")

    use = invoke("use", "artifact notebook 日本語")
    require_exit_code(use, 0)
    require_empty_stderr(use)

    editor_helper = root / "artifact editor helper.py"
    editor_helper.write_text(
        """from pathlib import Path
import os
import sys

Path(sys.argv[-1]).write_text(
    os.environ[\"MEMORIA_NOTE_ARTIFACT_EDITOR_TEXT\"],
    encoding=\"utf-8\",
    newline=\"\\n\",
)
""",
        encoding="utf-8",
        newline="\n",
    )
    page_name = "Page 日本語"
    page_body = "Published artifact body 日本語 😀"
    environment[EDITOR_TEXT_ENVIRONMENT_VARIABLE] = page_body
    new_page = invoke(
        "new",
        page_name,
        "--tag",
        "active",
        "--tag",
        "release-日本語",
        "--editor",
        sys.executable,
        f"--editor-arg={editor_helper}",
        "--editor-arg={file}",
    )
    require_exit_code(new_page, 0)
    require_empty_stderr(new_page)
    require_contains(new_page, f'Created page "{page_name}"')

    unsafe_page_name = "Other $x 'quote' [draft]* 日本"
    second_page = invoke(
        "new",
        unsafe_page_name,
        "--tag",
        "common",
        "--tag",
        "review",
        "--editor",
        sys.executable,
        f"--editor-arg={editor_helper}",
        "--editor-arg={file}",
    )
    require_exit_code(second_page, 0)
    require_empty_stderr(second_page)
    require_contains(second_page, f'Created page "{unsafe_page_name}"')

    corrupt_notebook = workspace / "corrupt.mnote"
    corrupt_notebook.write_text("not a SQLite database", encoding="utf-8")
    failure_workspace = root / "completion failure workspace"
    failure_workspace.mkdir()
    state_paths = (
        workspace,
        application_data,
        Path(environment["TMPDIR"]),
    )
    state_before_completion = snapshot_paths(state_paths)

    def invoke_candidates(
        tokens: Sequence[str],
        current: int,
    ) -> list[tuple[str, str, str, str]]:
        result = invoke(
            "completion",
            "candidates",
            "--protocol",
            "1",
            "--query-deadline-ms",
            "2000",
            "--current",
            str(current),
            "--",
            *tokens,
        )
        return require_completion_response(result)

    notebook_candidates = invoke_candidates(("mn", "use", ""), 2)
    if not any(
        kind == "notebook" and value == notebook_name
        for kind, value, _, _ in notebook_candidates
    ):
        raise VerificationError("artifact provider did not return the pilot notebook")

    page_candidates = invoke_candidates(("mn", "ls", ""), 2)
    if not any(
        kind == "page-name-pattern" and display == page_name
        for kind, _, display, _ in page_candidates
    ):
        raise VerificationError("artifact provider did not return the ls page candidate")

    tag_candidates = invoke_candidates(("mn", "ls", "--tag", ""), 3)
    if not any(
        kind == "tag-pattern" and display == "active"
        for kind, _, display, _ in tag_candidates
    ):
        raise VerificationError("artifact provider did not return the ls tag candidate")

    page_id_candidates = invoke_candidates(("mn", "cat", "--id", ""), 3)
    if not any(
        kind == "page-id" and description == page_name
        for kind, _, _, description in page_id_candidates
    ):
        raise VerificationError("artifact provider did not return the cat Page ID")

    provider_coverage = (
        (
            "find page pattern",
            ("mn", "find", "body", "--name", ""),
            "page-name-pattern",
            None,
            page_name,
        ),
        ("edit page", ("mn", "edit", "Page"), "page-name", page_name, None),
        (
            "new tag",
            ("mn", "new", "draft", "--tag", "rev"),
            "tag-label",
            "review",
            None,
        ),
        (
            "rename page",
            ("mn", "rename", "Page"),
            "page-name",
            page_name,
            None,
        ),
        (
            "delete Page ID",
            ("mn", "delete", "--id", ""),
            "page-id",
            None,
            None,
        ),
        ("get page", ("mn", "get", "Page"), "page-name", page_name, None),
        (
            "put tag",
            ("mn", "put", "input.txt", "--tag", "co"),
            "tag-label",
            "common",
            None,
        ),
        (
            "tag catalog",
            ("mn", "tags", "list", "act"),
            "tag-pattern",
            None,
            "active",
        ),
        (
            "tag target",
            ("mn", "tags", "show", "Page"),
            "page-name",
            page_name,
            None,
        ),
        (
            "tag add set",
            ("mn", "tags", "add", page_name, "--tag", "rev"),
            "tag-label",
            "review",
            None,
        ),
        (
            "tag remove set",
            ("mn", "tags", "remove", page_name, "--tag", "act"),
            "tag-label",
            "active",
            None,
        ),
        (
            "tag replace set",
            ("mn", "tags", "replace", page_name, "--tag", "co"),
            "tag-label",
            "common",
            None,
        ),
        (
            "tag clear target",
            ("mn", "tags", "clear", "Page"),
            "page-name",
            page_name,
            None,
        ),
        (
            "administrative notebook",
            ("mn", "notebooks", "backup", "--notebook", "artifact"),
            "notebook",
            notebook_name,
            None,
        ),
    )
    for (
        label,
        tokens,
        expected_kind,
        expected_value,
        expected_display,
    ) in provider_coverage:
        candidates = invoke_candidates(tokens, len(tokens) - 1)
        if not any(
            kind == expected_kind
            and (expected_value is None or value == expected_value)
            and (expected_display is None or display == expected_display)
            for kind, value, display, _ in candidates
        ):
            raise VerificationError(
                f"artifact provider did not return the {label} candidate"
            )

    for tokens in (
        ("mn", "rename", page_name, "replacement"),
        ("mn", "tags", "add", "--tag", "rev"),
    ):
        candidates = invoke_candidates(tokens, len(tokens) - 1)
        if candidates:
            raise VerificationError(
                "artifact provider returned candidates for a new value or "
                "unresolved mutation target"
            )

    corrupt_candidates = invoke_candidates(
        ("mn", "cat", "--notebook", "corrupt", ""),
        4,
    )
    if corrupt_candidates:
        raise VerificationError("corrupt notebook completion was not a zero response")

    missing_candidates = invoke_candidates(
        ("mn", "--workspace", str(failure_workspace), "cat", ""),
        4,
    )
    if missing_candidates:
        raise VerificationError("missing notebook completion was not a zero response")

    cross_shell_provider_candidates = {
        scenario.label: invoke_candidates(
            scenario.tokens,
            len(scenario.tokens) - 1,
        )
        for scenario in CROSS_SHELL_COMPLETION_SCENARIOS
    }
    zsh_cross_shell_candidates: dict[
        str,
        list[ZshCompletionCandidate],
    ] | None = None
    if rid == "linux-x64":
        zsh_cross_shell_candidates = run_zsh_completion_smoke(
            executable=executable,
            completion_script=completion.standard_output,
            explicit_deadline_completion_script=(
                explicit_deadline_completion_script
            ),
            workspace=workspace,
            environment=environment,
            root=root,
            timeout_seconds=timeout_seconds,
        )

    powershell_cross_shell_candidates = run_powershell_completion_smoke(
        executable=executable,
        completion_script=powershell_completion_script,
        explicit_deadline_completion_script=(
            explicit_powershell_completion_script
        ),
        workspace=workspace,
        environment=environment,
        root=root,
        timeout_seconds=timeout_seconds,
    )
    if zsh_cross_shell_candidates is not None:
        for scenario in CROSS_SHELL_COMPLETION_SCENARIOS:
            require_cross_shell_completion_conformance(
                scenario=scenario,
                provider_candidates=cross_shell_provider_candidates[scenario.label],
                zsh_candidates=zsh_cross_shell_candidates.get(scenario.label, ()),
                powershell_candidates=powershell_cross_shell_candidates.get(
                    scenario.label,
                    (),
                ),
            )

    state_after_completion = snapshot_paths(state_paths)
    if state_after_completion != state_before_completion:
        before_keys = set(state_before_completion)
        after_keys = set(state_after_completion)
        changed_keys = sorted(
            key
            for key in before_keys & after_keys
            if state_before_completion[key] != state_after_completion[key]
        )
        raise VerificationError(
            "completion changed workspace, configuration, database, log, or "
            "temporary state; "
            f"added={sorted(after_keys - before_keys)!r}, "
            f"removed={sorted(before_keys - after_keys)!r}, "
            f"changed={changed_keys!r}"
        )

    listed = invoke("ls", "--tag", "active", "--show-tags")
    require_exit_code(listed, 0)
    require_empty_stderr(listed)
    require_contains(listed, page_name)
    require_contains(listed, "active")
    require_contains(listed, "release-日本語")

    displayed = invoke("cat", page_name)
    require_exit_code(displayed, 0)
    require_empty_stderr(displayed)
    if displayed.standard_output.decode("utf-8", errors="strict") != page_body:
        raise VerificationError(
            format_command_failure(
                displayed.arguments,
                "did not preserve the page body",
                displayed.standard_output,
                displayed.standard_error,
            )
        )

    found = invoke(
        "find",
        "Published",
        "--name",
        "Page*",
        "--tag",
        "active",
        "--tag",
        "release-*",
        "--no-snippet",
    )
    require_exit_code(found, 0)
    require_empty_stderr(found)
    require_contains(found, page_name)

    tag_catalog = invoke("tags", "list", "--long")
    require_exit_code(tag_catalog, 0)
    require_empty_stderr(tag_catalog)
    require_contains(tag_catalog, "active")
    require_contains(tag_catalog, "release-日本語")

    tag_add = invoke("tags", "add", "--tag", "verified", page_name)
    require_exit_code(tag_add, 0)
    require_empty_stderr(tag_add)
    require_contains(tag_add, "changed; count=3")
    page_tags = invoke("tags", "show", page_name)
    require_exit_code(page_tags, 0)
    require_empty_stderr(page_tags)
    for label in ("active", "release-日本語", "verified"):
        require_contains(page_tags, label)

    put_source = root / "artifact input 日本語.md"
    put_body = "Put artifact body 日本語\r\nsecond line\n"
    put_source.write_bytes(put_body.encode("utf-8"))
    put_page_name = "artifact-input.md"
    put_result = invoke(
        "put",
        str(put_source),
        "--name",
        put_page_name,
        "--tag",
        "transfer",
    )
    require_exit_code(put_result, 0)
    require_empty_stderr(put_result)
    require_contains(put_result, "Put completed:")

    get_destination = root / "artifact output 日本語.md"
    get_result = invoke(
        "get",
        "--tag",
        "transfer",
        put_page_name,
        str(get_destination),
    )
    require_exit_code(get_result, 0)
    require_empty_stderr(get_result)
    require_contains(get_result, "Get completed:")
    require_file_bytes(
        get_destination,
        put_body.encode("utf-8"),
        "single-file get output",
    )

    import_source = root / "multi extension import 日本語"
    import_source.mkdir()
    (import_source / "Imported.txt").write_text(
        "imported text", encoding="utf-8", newline="\n"
    )
    (import_source / "Guide.md").write_text(
        "imported markdown", encoding="utf-8", newline="\n"
    )
    imported = invoke(
        "notebooks",
        "import",
        str(import_source),
        "--extension",
        ".txt",
        "--extension",
        ".md",
    )
    require_exit_code(imported, 0)
    require_empty_stderr(imported)
    require_contains(imported, "created=2")
    imported_markdown = invoke("cat", "Guide.md")
    require_exit_code(imported_markdown, 0)
    require_empty_stderr(imported_markdown)
    if imported_markdown.standard_output != b"imported markdown":
        raise VerificationError(
            format_command_failure(
                imported_markdown.arguments,
                "did not preserve an extension-aware imported page",
                imported_markdown.standard_output,
                imported_markdown.standard_error,
            )
        )

    compatibility_source = root / "v0.5 compatibility import 日本語"
    compatibility_source.mkdir()
    (compatibility_source / "Legacy.md.txt").write_text(
        "legacy mapping", encoding="utf-8", newline="\n"
    )
    compatibility_import = invoke(
        "notebooks",
        "import",
        str(compatibility_source),
        "--strip-extension",
    )
    require_exit_code(compatibility_import, 0)
    require_empty_stderr(compatibility_import)
    legacy_page = invoke("cat", "Legacy.md")
    require_exit_code(legacy_page, 0)
    require_empty_stderr(legacy_page)
    if legacy_page.standard_output != b"legacy mapping":
        raise VerificationError(
            format_command_failure(
                legacy_page.arguments,
                "did not reproduce v0.5 import naming",
                legacy_page.standard_output,
                legacy_page.standard_error,
            )
        )

    default_export = root / "default export 日本語"
    exported = invoke("notebooks", "export", str(default_export))
    require_exit_code(exported, 0)
    require_empty_stderr(exported)
    require_file_bytes(
        default_export / "artifact-input.md",
        put_body.encode("utf-8"),
        "default extension-preserving export",
    )

    compatibility_export = root / "v0.5 compatibility export 日本語"
    compatibility_exported = invoke(
        "notebooks",
        "export",
        str(compatibility_export),
        "--append-txt",
    )
    require_exit_code(compatibility_exported, 0)
    require_empty_stderr(compatibility_exported)
    require_file_bytes(
        compatibility_export / "artifact-input.md.txt",
        put_body.encode("utf-8"),
        "v0.5-compatible append-txt export",
    )

    checked = invoke("notebooks", "check", str(notebook_path))
    require_exit_code(checked, 0)
    require_empty_stderr(checked)
    require_contains(checked, "Notebook check: valid")
    require_contains(checked, "Issues: 0")

    rejected_migration_path = workspace / "migration output must not exist.mnote"
    rejected_migration = invoke(
        "notebooks",
        "migrate",
        str(notebook_path),
        "--output",
        str(rejected_migration_path),
    )
    require_exit_code(rejected_migration, 2)
    if rejected_migration.standard_output:
        raise VerificationError(
            format_command_failure(
                rejected_migration.arguments,
                "wrote current-source migration guidance to standard output",
                rejected_migration.standard_output,
                rejected_migration.standard_error,
            )
        )
    require_contains(rejected_migration, "schema v2 notebook", stream="stderr")
    require_contains(rejected_migration, "mn notebooks check", stream="stderr")
    if any(
        candidate.exists()
        for candidate in (
            rejected_migration_path,
            Path(str(rejected_migration_path) + "-journal"),
            Path(str(rejected_migration_path) + "-shm"),
            Path(str(rejected_migration_path) + "-wal"),
        )
    ):
        raise VerificationError(
            "current-source migration published an output file set: "
            f"{rejected_migration_path}"
        )

    repaired_name = "artifact repaired 日本語.mnote"
    repaired_path = workspace / repaired_name
    repaired = invoke(
        "notebooks",
        "repair",
        str(notebook_path),
        "--output",
        str(repaired_path),
    )
    require_exit_code(repaired, 0)
    require_empty_stderr(repaired)
    require_contains(repaired, "Notebook repair: completed")
    require_contains(repaired, "Output validation: passed")
    if not repaired_path.is_file():
        raise VerificationError(f"repair did not produce notebook: {repaired_path}")

    repaired_check = invoke("notebooks", "check", str(repaired_path))
    require_exit_code(repaired_check, 0)
    require_empty_stderr(repaired_check)
    require_contains(repaired_check, "Notebook check: valid")

    repaired_page = invoke(
        "cat",
        page_name,
        "--notebook",
        repaired_path.stem,
    )
    require_exit_code(repaired_page, 0)
    require_empty_stderr(repaired_page)
    if repaired_page.standard_output.decode("utf-8", errors="strict") != page_body:
        raise VerificationError(
            format_command_failure(
                repaired_page.arguments,
                "did not preserve the repaired page body",
                repaired_page.standard_output,
                repaired_page.standard_error,
            )
        )

    repaired_tags = invoke(
        "tags",
        "show",
        page_name,
        "--notebook",
        repaired_path.stem,
    )
    require_exit_code(repaired_tags, 0)
    require_empty_stderr(repaired_tags)
    for label in ("active", "release-日本語", "verified"):
        require_contains(repaired_tags, label)

    backup_path = workspace / "artifact backup 日本語.zip"
    backup = invoke("notebooks", "backup", str(backup_path))
    require_exit_code(backup, 0)
    require_empty_stderr(backup)
    if not backup_path.is_file():
        raise VerificationError(f"backup did not produce archive: {backup_path}")
    verify_backup_version(backup_path, expected_version)

    restore = invoke(
        "--workspace",
        str(restore_workspace),
        "notebooks",
        "restore",
        str(backup_path),
        "--target",
        "restored",
    )
    require_exit_code(restore, 0)
    require_empty_stderr(restore)
    restored_notebook = restore_workspace / "restored.mnote"
    if not restored_notebook.is_file():
        raise VerificationError(
            f"restore did not produce notebook: {restored_notebook}"
        )

    restored_page = invoke(
        "--workspace",
        str(restore_workspace),
        "cat",
        page_name,
        "--notebook",
        "restored",
    )
    require_exit_code(restored_page, 0)
    require_empty_stderr(restored_page)
    if restored_page.standard_output.decode("utf-8", errors="strict") != page_body:
        raise VerificationError(
            format_command_failure(
                restored_page.arguments,
                "did not preserve the restored page body",
                restored_page.standard_output,
                restored_page.standard_error,
            )
        )

    restored_tags = invoke(
        "--workspace",
        str(restore_workspace),
        "tags",
        "show",
        page_name,
        "--notebook",
        "restored",
    )
    require_exit_code(restored_tags, 0)
    require_empty_stderr(restored_tags)
    for label in ("active", "release-日本語", "verified"):
        require_contains(restored_tags, label)

    stream_backup = invoke("notebooks", "backup")
    require_exit_code(stream_backup, 0)
    require_empty_stderr(stream_backup)
    if not stream_backup.standard_output.startswith(b"PK"):
        raise VerificationError(
            format_command_failure(
                stream_backup.arguments,
                "did not write archive bytes to standard output",
                stream_backup.standard_output,
                stream_backup.standard_error,
            )
        )
    stream_restore = invoke(
        "--workspace",
        str(stream_restore_workspace),
        "notebooks",
        "restore",
        "-",
        "--target",
        "stream-restored",
        standard_input=stream_backup.standard_output,
    )
    require_exit_code(stream_restore, 0)
    require_empty_stderr(stream_restore)
    require_contains(stream_restore, "Restore completed")
    stream_restored_page = invoke(
        "--workspace",
        str(stream_restore_workspace),
        "cat",
        page_name,
        "--notebook",
        "stream-restored",
    )
    require_exit_code(stream_restored_page, 0)
    require_empty_stderr(stream_restored_page)
    if stream_restored_page.standard_output.decode("utf-8", errors="strict") != page_body:
        raise VerificationError(
            format_command_failure(
                stream_restored_page.arguments,
                "did not preserve the stream-restored page body",
                stream_restored_page.standard_output,
                stream_restored_page.standard_error,
            )
        )


def verify_backup_version(path: Path, expected_version: str) -> None:
    try:
        with zipfile.ZipFile(path) as archive:
            with archive.open("manifest.json") as manifest_file:
                manifest = json.load(manifest_file)
        actual = manifest["createdBy"]["version"]
    except (KeyError, OSError, ValueError, zipfile.BadZipFile) as error:
        raise VerificationError(f"unable to inspect backup manifest {path}: {error}") from error
    if actual != expected_version:
        raise VerificationError(
            f"backup creator version was {actual!r}; expected {expected_version!r}"
        )


def required_publish_files(rid: str, deployment_kind: str) -> tuple[str, ...]:
    executable = "mn" if rid == "linux-x64" else "mn.exe"
    if deployment_kind == "native-aot":
        if rid == "linux-x64":
            return (executable, "mn.dbg", "libe_sqlite3.so")
        return (executable, "mn.pdb", "e_sqlite3.dll")

    common = ("mn.dll", "mn.deps.json", "mn.runtimeconfig.json")
    if rid == "linux-x64":
        return (
            "mn",
            *common,
            "libhostfxr.so",
            "libhostpolicy.so",
            "libe_sqlite3.so",
        )
    return (
        "mn.exe",
        *common,
        "hostfxr.dll",
        "hostpolicy.dll",
        "e_sqlite3.dll",
    )


def validate_native_executable_format(executable: Path, rid: str) -> None:
    try:
        with executable.open("rb") as stream:
            header = stream.read(4096)
    except OSError as error:
        raise VerificationError(
            f"unable to inspect native executable {executable}: {error}"
        ) from error
    if rid == "linux-x64":
        if (
            len(header) < 20
            or header[:4] != b"\x7fELF"
            or header[4] != 2
            or header[5] != 1
            or int.from_bytes(header[18:20], "little") != 0x3E
        ):
            raise VerificationError(
                f"Native AOT linux-x64 executable is not ELF x86-64: {executable}"
            )
        return

    if len(header) < 64 or header[:2] != b"MZ":
        raise VerificationError(
            f"Native AOT win-x64 executable is not a PE image: {executable}"
        )
    pe_offset = int.from_bytes(header[0x3C:0x40], "little")
    if (
        pe_offset + 6 > len(header)
        or header[pe_offset : pe_offset + 4] != b"PE\0\0"
        or int.from_bytes(header[pe_offset + 4 : pe_offset + 6], "little") != 0x8664
    ):
        raise VerificationError(
            f"Native AOT win-x64 executable is not PE x64: {executable}"
        )


def validate_published_layout(
    executable: Path,
    rid: str,
    deployment_kind: str,
) -> None:
    expected_name = "mn" if rid == "linux-x64" else "mn.exe"
    if executable.name != expected_name:
        raise VerificationError(
            f"{rid} executable must be named {expected_name!r}: {executable}"
        )
    if not executable.is_file():
        raise VerificationError(f"published executable does not exist: {executable}")
    missing = [
        name
        for name in required_publish_files(rid, deployment_kind)
        if not (executable.parent / name).is_file()
    ]
    if missing:
        raise VerificationError(
            f"published {rid} layout is missing: {', '.join(missing)}"
        )
    if (
        rid == "linux-x64"
        and os.name != "nt"
        and executable.stat().st_mode & 0o111 == 0
    ):
        raise VerificationError(f"Linux executable bit is not set: {executable}")
    if deployment_kind == "native-aot":
        forbidden = (
            "mn.dll",
            "mn.deps.json",
            "mn.runtimeconfig.json",
            "hostfxr.dll",
            "hostpolicy.dll",
            "coreclr.dll",
            "libhostfxr.so",
            "libhostpolicy.so",
            "libcoreclr.so",
        )
        unexpected = [
            name for name in forbidden if (executable.parent / name).exists()
        ]
        if unexpected:
            raise VerificationError(
                "Native AOT layout contains managed runtime files: "
                + ", ".join(unexpected)
            )
        validate_native_executable_format(executable, rid)


def read_package_artifact(
    *,
    package_results: Path,
    rid: str,
    deployment_kind: str,
    expected_version: str,
    publish_executable: Path,
) -> PackageArtifact:
    try:
        data = read_json(package_results)
    except (OSError, ValueError) as error:
        raise VerificationError(
            f"unable to read package results {package_results}: {error}"
        ) from error
    if not isinstance(data, dict):
        raise VerificationError("package results must be a JSON object")
    if data.get("schema_version") != SCHEMA_VERSION:
        raise VerificationError(
            f"unsupported package result schema: {data.get('schema_version')!r}"
        )
    version = data.get("version")
    tag = data.get("tag")
    source_commit = data.get("source_commit")
    if not isinstance(source_commit, str) or not COMMIT_PATTERN.fullmatch(source_commit):
        raise VerificationError("package results require a full source commit")
    if version != expected_version or tag != f"v{expected_version}":
        raise VerificationError(
            f"package version/tag was {version!r}/{tag!r}; expected "
            f"{expected_version!r}/'v{expected_version}'"
        )
    if data.get("deployment_kind") != deployment_kind:
        raise VerificationError(
            f"package deployment kind was {data.get('deployment_kind')!r}; "
            f"expected {deployment_kind!r}"
        )
    artifacts = data.get("artifacts")
    if not isinstance(artifacts, list) or not all(isinstance(item, dict) for item in artifacts):
        raise VerificationError("package results require an artifact inventory")
    records = [item for item in artifacts if item.get("rid") == rid]
    if len(records) != 1:
        raise VerificationError(
            f"package results must contain exactly one {rid} artifact"
        )
    record = records[0]
    try:
        recorded_executable = Path(record["executable"]).resolve()
        artifact = PackageArtifact(
            tag=tag,
            version=version,
            source_commit=source_commit,
            rid=rid,
            deployment_kind=deployment_kind,
            publish_directory=Path(record["publish_directory"]).resolve(),
            executable=recorded_executable,
            publish_log=Path(record["publish_log"]).resolve(),
            warnings=tuple(record["warnings"]),
            archive=Path(record["archive"]).resolve(),
            archive_root=record["archive_root"],
            checksum_file=Path(data["checksum_file"]).resolve(),
            sha256=record["sha256"],
        )
    except (KeyError, TypeError) as error:
        raise VerificationError(
            f"package results contain an incomplete {rid} artifact"
        ) from error
    if not recorded_executable.is_file() or not publish_executable.is_file():
        raise VerificationError("publish executable is missing")
    if not os.path.samefile(recorded_executable, publish_executable):
        raise VerificationError(
            "explicit publish executable does not match package results: "
            f"{publish_executable} != {recorded_executable}"
        )
    if artifact.publish_directory != recorded_executable.parent:
        raise VerificationError(
            "package publish directory does not contain its recorded executable"
        )
    if record.get("deployment_kind") != deployment_kind:
        raise VerificationError("package artifact deployment kind does not match")
    if not artifact.publish_log.is_file():
        raise VerificationError(f"publish log is missing: {artifact.publish_log}")
    if deployment_kind == "native-aot" and artifact.warnings:
        raise VerificationError(
            "Native AOT package contains publish warnings: "
            + " | ".join(artifact.warnings)
        )
    return artifact


def sha256(path: Path) -> str:
    digest = hashlib.sha256()
    try:
        with path.open("rb") as source:
            for block in iter(lambda: source.read(1024 * 1024), b""):
                digest.update(block)
    except OSError as error:
        raise VerificationError(f"unable to hash {path}: {error}") from error
    return digest.hexdigest()


def verify_checksum(artifact: PackageArtifact) -> None:
    if not artifact.archive.is_file():
        raise VerificationError(f"release archive is missing: {artifact.archive}")
    if not artifact.checksum_file.is_file():
        raise VerificationError(
            f"release checksum file is missing: {artifact.checksum_file}"
        )
    actual = sha256(artifact.archive)
    if actual != artifact.sha256:
        raise VerificationError(
            f"archive SHA-256 was {actual}; package results expected {artifact.sha256}"
        )
    try:
        lines = artifact.checksum_file.read_text(encoding="utf-8").splitlines()
    except (OSError, UnicodeDecodeError) as error:
        raise VerificationError(
            f"unable to read checksum file {artifact.checksum_file}: {error}"
        ) from error
    matches = []
    for line in lines:
        parts = line.split("  ", maxsplit=1)
        if len(parts) == 2 and parts[1] == artifact.archive.name:
            matches.append(parts[0])
    if matches != [actual]:
        raise VerificationError(
            f"checksum file must contain one matching entry for {artifact.archive.name}"
        )


def expected_archive_name(artifact: DistributionArtifact) -> str:
    extension = ".tar.gz" if artifact.rid == "linux-x64" else ".zip"
    return f"mn-{artifact.tag}-{artifact.rid}{extension}"


def validate_member_name(name: str, expected_root: str) -> str:
    if "\\" in name or name.startswith("/"):
        raise VerificationError(f"archive contains unsafe path: {name!r}")
    normalized = name.rstrip("/")
    path = PurePosixPath(normalized)
    if not normalized or path.is_absolute() or ".." in path.parts:
        raise VerificationError(f"archive contains unsafe path: {name!r}")
    if normalized != path.as_posix():
        raise VerificationError(f"archive contains a non-normalized path: {name!r}")
    if not path.parts or path.parts[0] != expected_root:
        raise VerificationError(
            f"archive entry is outside the expected root {expected_root!r}: {name!r}"
        )
    try:
        validate_relative_path(normalized)
    except ValueError as error:
        raise VerificationError(str(error)) from error
    return path.as_posix()


def inspect_tar_archive(path: Path, expected_root: str) -> list[ArchiveMember]:
    members: list[ArchiveMember] = []
    try:
        with path.open("rb") as compressed:
            header = compressed.read(10)
        with tarfile.open(path, "r:gz") as archive:
            for member in archive.getmembers():
                name = validate_member_name(member.name, expected_root)
                if member.issym() or member.islnk():
                    raise VerificationError(
                        f"archive contains a symbolic or hard link: {member.name!r}"
                    )
                if member.type not in (tarfile.DIRTYPE, tarfile.REGTYPE):
                    raise VerificationError(
                        f"archive contains unsupported entry: {member.name!r}"
                    )
                if member.mtime != 0 or member.uid != 0 or member.gid != 0 or member.uname or member.gname:
                    raise VerificationError(f"non-reproducible tar metadata: {name}")
                members.append(
                    ArchiveMember(name, member.isdir(), stat.S_IMODE(member.mode))
                )
        if len(header) != 10 or header[4:8] != b"\0" * 4 or header[3] & 0x08:
            raise VerificationError("non-reproducible gzip metadata")
    except (OSError, tarfile.TarError) as error:
        raise VerificationError(f"unable to inspect tar archive {path}: {error}") from error
    return members


def inspect_zip_archive(path: Path, expected_root: str) -> list[ArchiveMember]:
    members: list[ArchiveMember] = []
    try:
        with zipfile.ZipFile(path) as archive:
            for info in archive.infolist():
                name = validate_member_name(info.orig_filename, expected_root)
                if info.orig_filename != info.filename:
                    raise VerificationError(f"unsafe ZIP entry name: {info.orig_filename!r}")
                mode = (info.external_attr >> 16) & 0xFFFF
                if stat.S_ISLNK(mode):
                    raise VerificationError(
                        f"archive contains a symbolic link: {info.filename!r}"
                    )
                if info.flag_bits & 1:
                    raise VerificationError(f"encrypted ZIP entry: {name}")
                expected_type = stat.S_IFDIR if info.is_dir() else stat.S_IFREG
                if stat.S_IFMT(mode) != expected_type:
                    raise VerificationError(f"unsupported ZIP entry type: {name}")
                if info.date_time != (1980, 1, 1, 0, 0, 0) or info.create_system != 3:
                    raise VerificationError(f"non-reproducible ZIP metadata: {name}")
                members.append(
                    ArchiveMember(name, info.is_dir(), stat.S_IMODE(mode))
                )
    except (OSError, zipfile.BadZipFile) as error:
        raise VerificationError(f"unable to inspect ZIP archive {path}: {error}") from error
    return members


def inspect_archive(artifact: DistributionArtifact) -> list[ArchiveMember]:
    expected_name = expected_archive_name(artifact)
    expected_root = f"mn-{artifact.tag}-{artifact.rid}"
    if artifact.archive.name != expected_name:
        raise VerificationError(
            f"archive name was {artifact.archive.name!r}; expected {expected_name!r}"
        )
    if artifact.archive_root != expected_root:
        raise VerificationError(
            f"archive root was {artifact.archive_root!r}; expected {expected_root!r}"
        )
    members = (
        inspect_tar_archive(artifact.archive, expected_root)
        if artifact.rid == "linux-x64"
        else inspect_zip_archive(artifact.archive, expected_root)
    )
    names = [member.name for member in members]
    try:
        validate_inventory(names)
    except ValueError as error:
        raise VerificationError(str(error)) from error
    if names != sorted(names):
        raise VerificationError("archive entries are not sorted by path")
    member_by_name = {member.name: member for member in members}
    root = member_by_name.get(expected_root)
    if root is None or not root.is_directory:
        raise VerificationError("archive does not contain its single root directory")
    required = {
        f"{expected_root}/LICENSE",
        f"{expected_root}/README.md",
        f"{expected_root}/{MANIFEST_PATH}",
        *(
            f"{expected_root}/{name}"
            for name in required_publish_files(
                artifact.rid,
                artifact.deployment_kind,
            )
        ),
    }
    missing = sorted(required - {member.name for member in members if not member.is_directory})
    if missing:
        raise VerificationError(
            "archive is missing required entries: " + ", ".join(missing)
        )
    if artifact.rid == "linux-x64":
        executable = member_by_name[f"{expected_root}/mn"]
        if executable.mode & 0o111 == 0:
            raise VerificationError("Linux archive executable bit is not set")
    expected_executable = f"{expected_root}/" + (
        "mn" if artifact.rid == "linux-x64" else "mn.exe"
    )
    for member in members:
        if member.name != expected_root:
            parent = member_by_name.get(PurePosixPath(member.name).parent.as_posix())
            if parent is None or not parent.is_directory:
                raise VerificationError(f"archive entry has no directory parent: {member.name}")
        expected_mode = (
            0o755
            if member.is_directory or member.name == expected_executable
            else 0o644
        )
        if member.mode != expected_mode:
            raise VerificationError(
                f"archive entry {member.name!r} has mode {member.mode:04o}; "
                f"expected {expected_mode:04o}"
            )
    reference = member_by_name.get(f"{expected_root}/reference")
    if reference is None or not reference.is_directory:
        raise VerificationError("archive is missing the public reference directory")
    return members


def extract_archive(
    artifact: DistributionArtifact,
    members: Sequence[ArchiveMember],
    destination: Path,
) -> Path:
    if destination.exists():
        raise VerificationError(f"archive extraction destination exists: {destination}")
    destination.mkdir(parents=True)
    member_by_name = {member.name: member for member in members}
    if artifact.rid == "linux-x64":
        extract_tar(artifact.archive, destination, member_by_name)
    else:
        extract_zip(artifact.archive, destination, member_by_name)
    return destination / artifact.archive_root


def extract_tar(
    archive_path: Path,
    destination: Path,
    members: dict[str, ArchiveMember],
) -> None:
    with tarfile.open(archive_path, "r:gz") as archive:
        for info in archive.getmembers():
            name = info.name.rstrip("/")
            member = members[name]
            target = destination.joinpath(*PurePosixPath(name).parts)
            if member.is_directory:
                target.mkdir(parents=True, exist_ok=False)
            else:
                target.parent.mkdir(parents=True, exist_ok=True)
                source = archive.extractfile(info)
                if source is None:
                    raise VerificationError(f"unable to extract archive entry: {name}")
                with source, target.open("xb") as output:
                    shutil.copyfileobj(source, output)
                target.chmod(member.mode)


def extract_zip(
    archive_path: Path,
    destination: Path,
    members: dict[str, ArchiveMember],
) -> None:
    with zipfile.ZipFile(archive_path) as archive:
        for info in archive.infolist():
            name = info.filename.rstrip("/")
            member = members[name]
            target = destination.joinpath(*PurePosixPath(name).parts)
            if member.is_directory:
                target.mkdir(parents=True, exist_ok=False)
            else:
                target.parent.mkdir(parents=True, exist_ok=True)
                with archive.open(info) as source, target.open("xb") as output:
                    shutil.copyfileobj(source, output)
                target.chmod(member.mode)


def verify_extracted_distribution(
    artifact: DistributionArtifact, extracted_root: Path, members: Sequence[ArchiveMember],
    documents: dict[str, bytes], compatibility: dict,
) -> None:
    files = {member.name.removeprefix(artifact.archive_root + "/")
             for member in members if not member.is_directory}
    expected = create_manifest(tag=artifact.tag, source_commit=artifact.source_commit,
                               rid=artifact.rid, deployment_kind=artifact.deployment_kind,
                               compatibility=compatibility)
    validate_document_bytes(extracted_root, documents)
    validate_manifest(extracted_root, expected, files)
    validate_offline_links(extracted_root, files)
    validate_published_layout(extracted_root / expected["artifact"]["executable"],
                              artifact.rid, artifact.deployment_kind)


def verify_distribution_pair(*, directory: Path, tag: str, source_commit: str,
                             repository_root: Path, root: Path) -> None:
    validate_expected_version(tag.removeprefix("v"))
    if not tag.startswith("v"):
        raise VerificationError("release tag must begin with v")
    documents = committed_documents(repository_root, source_commit)
    compatibility = load_compatibility(repository_root, load_schema(repository_root))
    for rid in SUPPORTED_RIDS:
        archive_root = f"mn-{tag}-{rid}"
        suffix = ".tar.gz" if rid == "linux-x64" else ".zip"
        artifact = DistributionArtifact(
            tag=tag, version=tag[1:], source_commit=source_commit, rid=rid,
            deployment_kind="native-aot", archive=directory / (archive_root + suffix),
            archive_root=archive_root,
        )
        members = inspect_archive(artifact)
        extracted_root = extract_archive(artifact, members, root / rid)
        verify_extracted_distribution(artifact, extracted_root, members, documents, compatibility)


def verify_manifest_independence(executable: Path, expected_version: str, root: Path,
                                 timeout_seconds: float) -> None:
    manifest_path = executable.parent / MANIFEST_PATH
    original = manifest_path.read_bytes()
    environment = isolated_environment(root)
    try:
        manifest_path.unlink()
        for corrupt in (False, True):
            if corrupt:
                manifest_path.write_bytes(b"{invalid-json")
            result = run_command(executable=executable, arguments=("--version",),
                                 working_directory=root, environment=environment,
                                 timeout_seconds=timeout_seconds)
            require_exit_code(result, 0)
            require_empty_stderr(result)
            stdout = decode_utf8(result.standard_output, "stdout", result).replace("\r\n", "\n")
            if stdout != f"mn {expected_version}\n":
                raise VerificationError("missing or corrupt release manifest affected executable version")
    finally:
        manifest_path.write_bytes(original)


def verify_package(
    *,
    package_results: Path,
    publish_executable: Path,
    rid: str,
    deployment_kind: str,
    expected_version: str,
    root: Path,
    timeout_seconds: float,
    smoke_runner: SmokeRunner = run_artifact_smoke,
    repository_root: Path = Path(__file__).resolve().parents[2],
) -> None:
    artifact = read_package_artifact(
        package_results=package_results,
        rid=rid,
        deployment_kind=deployment_kind,
        expected_version=expected_version,
        publish_executable=publish_executable,
    )
    verify_checksum(artifact)
    members = inspect_archive(artifact)
    extracted_root = extract_archive(
        artifact, members, root / "archive extraction",
    )
    documents = committed_documents(repository_root, artifact.source_commit)
    compatibility = load_compatibility(repository_root, load_schema(repository_root))
    verify_extracted_distribution(artifact, extracted_root, members, documents, compatibility)
    smoke_runner(
        publish_executable, rid, deployment_kind, expected_version,
        root / "publish smoke", timeout_seconds,
    )
    extracted_executable = extracted_root / (
        "mn" if rid == "linux-x64" else "mn.exe"
    )
    smoke_runner(
        extracted_executable,
        rid,
        deployment_kind,
        expected_version,
        root / "archive smoke",
        timeout_seconds,
    )
    verify_manifest_independence(extracted_executable, expected_version, root / "manifest smoke",
                                 timeout_seconds)


def main(arguments: Sequence[str] | None = None) -> int:
    parsed = parse_arguments(sys.argv[1:] if arguments is None else arguments)
    try:
        if parsed.mode == "distribution":
            with tempfile.TemporaryDirectory(prefix="release-distribution-") as directory:
                verify_distribution_pair(directory=parsed.directory, tag=parsed.tag,
                                         source_commit=parsed.source_commit,
                                         repository_root=parsed.repository_root.resolve(), root=Path(directory))
            print("Both release distributions match the verified source commit.")
            return 0
        validate_expected_version(parsed.expected_version)
        temporary_parent = resolve_temporary_root(parsed.temporary_root)
        if parsed.mode == "smoke":
            executable = resolve_existing_file(
                parsed.executable,
                "published executable",
            )
            execute_with_temporary_root(
                parent=temporary_parent,
                cleanup_on_failure=parsed.cleanup_on_failure,
                action=lambda root: run_artifact_smoke(
                    executable,
                    parsed.rid,
                    parsed.deployment_kind,
                    parsed.expected_version,
                    root,
                    parsed.timeout_seconds,
                ),
            )
        else:
            package_results = resolve_existing_file(
                parsed.package_results,
                "package results",
            )
            publish_executable = resolve_existing_file(
                parsed.publish_executable,
                "publish executable",
            )
            execute_with_temporary_root(
                parent=temporary_parent,
                cleanup_on_failure=parsed.cleanup_on_failure,
                action=lambda root: verify_package(
                    package_results=package_results,
                    publish_executable=publish_executable,
                    rid=parsed.rid,
                    deployment_kind=parsed.deployment_kind,
                    expected_version=parsed.expected_version,
                    root=root,
                    timeout_seconds=parsed.timeout_seconds,
                    repository_root=parsed.repository_root.resolve(),
                ),
            )
    except (OSError, VerificationError, ValueError) as error:
        print(f"error: {error}", file=sys.stderr)
        return 1
    print(
        f"Release artifact verification passed: {parsed.mode} "
        f"{parsed.deployment_kind} {parsed.rid} {parsed.expected_version}"
    )
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
