"""Public release manifest v1 generation and validation."""

from __future__ import annotations

import json
import re
from pathlib import Path

from jsonschema import Draft202012Validator, SchemaError, ValidationError, validators


SCHEMA_PATH = "reference/release/release-manifest-v1.schema.json"
DESCRIPTOR_PATH = ".github/scripts/release-compatibility.json"
MANIFEST_PATH = "release-manifest.json"
COMMIT_PATTERN = re.compile(r"[0-9a-f]{40}")
TAG_PATTERN = re.compile(r"v(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)")
DOCUMENTATION = {
    "readme": "README.md",
    "userGuide": "reference/user-guide.md",
    "api": "reference/cli-api/v1/README.md",
    "completion": "reference/completion/README.md",
    "dataAndRecovery": "reference/data-protection/README.md",
}

# JSON Schema allows integral floats; this contract requires integer tokens.
StrictValidator = validators.extend(
    Draft202012Validator,
    type_checker=Draft202012Validator.TYPE_CHECKER.redefine(
        "integer", lambda _, value: type(value) is int
    ),
)


def reject_duplicate_keys(pairs):
    result = {}
    for key, value in pairs:
        if key in result:
            raise ValueError(f"duplicate JSON property: {key}")
        result[key] = value
    return result


def reject_constant(value):
    raise ValueError(f"invalid JSON constant: {value}")


def read_json(path: Path):
    return json.loads(
        path.read_bytes().decode("utf-8"),
        object_pairs_hook=reject_duplicate_keys,
        parse_constant=reject_constant,
    )


def json_bytes(value) -> bytes:
    return (json.dumps(value, indent=2, ensure_ascii=False, allow_nan=False) + "\n").encode("utf-8")


def validate_schema(value, schema, purpose: str) -> None:
    try:
        StrictValidator(schema).validate(value)
    except ValidationError as error:
        raise ValueError(f"{purpose}: {error.json_path}: {error.message}") from error


def load_schema(root: Path) -> dict:
    schema = read_json(root / SCHEMA_PATH)
    try:
        Draft202012Validator.check_schema(schema)
    except SchemaError as error:
        raise ValueError(f"invalid release manifest schema: {error.message}") from error
    return schema


def load_compatibility(root: Path, schema: dict) -> dict:
    descriptor = read_json(root / DESCRIPTOR_PATH)
    validate_schema(descriptor, schema["$defs"]["compatibility"], "release compatibility")
    notebook = descriptor["notebook"]
    if notebook["currentSchema"] not in notebook["readableSchemas"]:
        raise ValueError("current notebook schema must be readable")
    if set(notebook["readableSchemas"]) & set(notebook["migrationInputSchemas"]):
        raise ValueError("readable and migration-only notebook schemas overlap")
    archive = descriptor["archive"]
    if archive["writeContentModel"] not in archive["restoreContentModels"]:
        raise ValueError("written archive content model must be restorable")
    if set(archive["restoreContentModels"]) & set(archive["migrationInputContentModels"]):
        raise ValueError("restore and migration-only archive models overlap")
    return descriptor


def create_manifest(*, tag: str, source_commit: str, rid: str,
                    deployment_kind: str, compatibility: dict) -> dict:
    if not TAG_PATTERN.fullmatch(tag) or not COMMIT_PATTERN.fullmatch(source_commit):
        raise ValueError("manifest requires a strict release tag and full source commit")
    if rid not in ("linux-x64", "win-x64"):
        raise ValueError(f"unsupported release RID: {rid}")
    root = f"mn-{tag}-{rid}"
    windows = rid == "win-x64"
    return {
        "format": "memorianote.release-manifest",
        "manifestVersion": 1,
        "schema": SCHEMA_PATH,
        "product": {"version": tag[1:], "tag": tag, "sourceCommit": source_commit},
        "artifact": {
            "rid": rid,
            "deploymentKind": deployment_kind,
            "archiveName": root + (".zip" if windows else ".tar.gz"),
            "archiveRoot": root,
            "executable": "mn.exe" if windows else "mn",
        },
        "compatibility": compatibility,
        "documentation": DOCUMENTATION.copy(),
    }


def validate_manifest(root: Path, expected: dict, inventory: set[str]) -> None:
    path = root / MANIFEST_PATH
    actual = read_json(path)
    schema = load_schema(root)
    validate_schema(actual, schema, "release manifest")
    if actual != expected:
        raise ValueError("release manifest does not match expected source, artifact or compatibility")
    if path.read_bytes() != json_bytes(expected):
        raise ValueError("release manifest is not canonical UTF-8 JSON")
    paths = [actual["schema"], actual["artifact"]["executable"],
             actual["compatibility"]["cliApi"]["reference"],
             *actual["documentation"].values()]
    for target in paths:
        if target not in inventory:
            raise ValueError(f"release manifest path is missing: {target}")
