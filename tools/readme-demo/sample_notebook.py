"""Shared sample creation and read-only verification through the public CLI API."""

import collections
import json
import os
from pathlib import Path
import subprocess
import tempfile
import uuid

SOURCE = Path(__file__).resolve().parent / "sample"
MAX_SAMPLE_BYTES = 256 * 1024
SIDECARS = ("-journal", "-wal", "-shm")


def manifest():
    return json.loads((SOURCE / "manifest.json").read_text(encoding="utf-8"))


def body_bytes(page):
    return (SOURCE / page["body"]).read_bytes()


def isolated_environment(state):
    state.mkdir(parents=True, exist_ok=True)
    environment = os.environ.copy()
    environment.update({
        "HOME": str(state),
        "ZDOTDIR": str(state),
        "XDG_CONFIG_HOME": str(state / "config"),
        "XDG_DATA_HOME": str(state / "data"),
        "XDG_CACHE_HOME": str(state / "cache"),
        "MEMORIA_NOTE_APPLICATION_DATA_DIRECTORY": str(state / "memoria-note"),
    })
    return environment


def api(executable, workspace, environment, operation, *arguments, body=None):
    result = subprocess.run(
        [str(executable), "api", "v1", operation, *arguments],
        cwd=workspace, env=environment, input=body,
        stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=30, check=False,
    )
    try:
        response = json.loads(result.stdout.decode("utf-8"))
    except (UnicodeError, ValueError) as error:
        raise RuntimeError(f"{operation} returned invalid JSON: {result.stderr!r}") from error
    if (result.returncode != 0 or response.get("format") != "memorianote.cli-api"
            or response.get("version") != 1 or response.get("operation") != operation
            or response.get("outcome") != "success" or response.get("exitStatus") != 0):
        raise RuntimeError(f"{operation} failed: {response}")
    return response["data"]


def check_file(path):
    if not path.is_file() or path.is_symlink() or path.suffix != ".mnote":
        raise ValueError(f"Expected a regular .mnote file: {path}")
    if not 0 < path.stat().st_size <= MAX_SAMPLE_BYTES:
        raise ValueError(f"Sample exceeds its size limit or is empty: {path}")
    for suffix in SIDECARS:
        sidecar = path.with_name(path.name + suffix)
        if sidecar.exists() or sidecar.is_symlink():
            raise ValueError(f"Unexpected SQLite sidecar: {sidecar}")
    with path.open("rb") as stream:
        if stream.read(16) != b"SQLite format 3\x00":
            raise ValueError(f"Invalid SQLite signature: {path}")


def inspect_sample(executable, path, environment):
    """Validate the staged notebook and return its actual Page IDs by name."""
    check_file(path)
    workspace = path.parent
    target = ("--notebook", path.name)
    expected = manifest()
    report = api(executable, workspace, environment, "notebooks.check", path.name)
    if (not report["valid"] or report["formatVersion"] != 2
            or report["issueCount"] != 0 or report["sourceModified"]):
        raise ValueError(f"Sample did not pass notebook validation: {report}")
    metadata = api(executable, workspace, environment, "notebooks.metadata.get", *target)
    managed = metadata["managed"]
    if (managed["title"] != expected["title"] or managed["description"] != expected["description"]
            or managed["author"] or managed["tag"] or managed["readOnly"] or metadata["extensions"]):
        raise ValueError("Unexpected sample notebook metadata")
    listing = api(executable, workspace, environment, "pages.list", "--include-tags", *target)
    pages = {page["name"]: page for page in listing["pages"]}
    expected_pages = expected["pages"]
    if (listing["hasMore"] or len(listing["pages"]) != len(expected_pages)
            or set(pages) != {page["name"] for page in expected_pages}):
        raise ValueError("Unexpected sample page inventory")
    ids = {}
    for page in expected_pages:
        actual = pages[page["name"]]
        page_id = actual["pageId"]
        if (str(uuid.UUID(page_id)) != page_id or page_id in ids.values()
                or actual["revision"] != 1 or sorted(actual["tags"]) != sorted(page["tags"])):
            raise ValueError(f"Unexpected sample identity or tags: {page['name']}")
        detail = api(executable, workspace, environment, "pages.get", "--id", page_id, *target)
        if detail["body"].encode("utf-8") != body_bytes(page):
            raise ValueError(f"Unexpected sample body: {page['name']}")
        ids[page["name"]] = page_id
    expected_tags = collections.Counter(tag for page in expected_pages for tag in page["tags"])
    tags = api(executable, workspace, environment, "tags.list", *target)["tags"]
    if {tag["label"]: tag["usageCount"] for tag in tags} != expected_tags:
        raise ValueError("Unexpected sample tag inventory")
    check_file(path)
    return ids


def verify_sample(executable, source):
    """Use an isolated copy so validation cannot modify the original notebook."""
    check_file(source)
    original = source.read_bytes()
    with tempfile.TemporaryDirectory(prefix="mn-sample-") as directory:
        root = Path(directory)
        workspace = root / "workspace"
        workspace.mkdir()
        copy = workspace / manifest()["notebook"]
        copy.write_bytes(original)
        ids = inspect_sample(executable, copy, isolated_environment(root / "state"))
        if copy.read_bytes() != original:
            raise ValueError("Sample verification modified the staged notebook")
    if source.read_bytes() != original:
        raise ValueError("Source sample changed during verification")
    check_file(source)
    return ids
