"""Collect exact committed public files and validate offline navigation."""

from __future__ import annotations

import hashlib
import re
import stat
import subprocess
import unicodedata
from collections import Counter
from html.parser import HTMLParser
from pathlib import Path, PurePosixPath
from urllib.parse import unquote, urlsplit

from markdown_it import MarkdownIt

from release_manifest import COMMIT_PATTERN, DESCRIPTOR_PATH

TEXT_SUFFIXES = {".md", ".json", ".ndjson", ".svg", ".txt"}
WINDOWS_RESERVED = re.compile(r"(?:con|prn|aux|nul|com[1-9¹²³]|lpt[1-9¹²³])(?:\..*)?", re.IGNORECASE)


def validate_relative_path(name: str) -> None:
    path = PurePosixPath(name)
    if not name or name != path.as_posix() or path.is_absolute() or not path.parts:
        raise ValueError(f"unsafe or non-normalized path: {name!r}")
    for part in path.parts:
        if (part in (".", "..") or part.endswith((" ", ".")) or
                any(c in '<>:"\\|?*' or ord(c) < 32 for c in part) or
                WINDOWS_RESERVED.fullmatch(part)):
            raise ValueError(f"unsafe path: {name!r}")


def validate_inventory(names: list[str]) -> None:
    seen = {}
    for name in names:
        validate_relative_path(name)
        for path in (PurePosixPath(name), *PurePosixPath(name).parents):
            if path == PurePosixPath("."):
                continue
            spelling = path.as_posix()
            folded = spelling.casefold()
            previous = seen.setdefault(folded, spelling)
            if previous != spelling:
                raise ValueError(f"case collision: {previous!r} and {spelling!r}")
    if len(names) != len(set(names)):
        raise ValueError("duplicate entry names")


def git(repository: Path, *arguments: str, input_data: bytes | None = None) -> bytes:
    result = subprocess.run(("git", *arguments), cwd=repository, input=input_data, capture_output=True)
    if result.returncode:
        raise ValueError(f"git {arguments[0]} failed: {result.stderr.decode('utf-8', errors='replace')}")
    return result.stdout


def validate_source_commit(repository: Path, source_commit: str) -> None:
    if not COMMIT_PATTERN.fullmatch(source_commit):
        raise ValueError("source commit must be a full lowercase hexadecimal commit ID")
    if git(repository, "rev-parse", "HEAD").decode("ascii").strip() != source_commit:
        raise ValueError("source commit does not match checkout HEAD")
    if git(repository, "status", "--porcelain", "--untracked-files=no"):
        raise ValueError("release packaging requires a clean tracked working tree")
    untracked = git(repository, "ls-files", "--others", "--exclude-standard", "-z", "--",
                    "cli", "core", "*.props", "*.targets", "global.json", "NuGet.Config", "nuget.config")
    if untracked:
        raise ValueError("release packaging requires all non-ignored build inputs to be committed")


def is_public_text(name: str) -> bool:
    return name == "LICENSE" or PurePosixPath(name).suffix in TEXT_SUFFIXES


def validate_text(name: str, data: bytes) -> str:
    if data.startswith(b"\xef\xbb\xbf") or b"\r" in data:
        raise ValueError(f"public text must use UTF-8 without BOM and LF: {name}")
    try:
        return data.decode("utf-8")
    except UnicodeDecodeError as error:
        raise ValueError(f"public text is not UTF-8: {name}") from error


def validate_text_attributes(repository: Path, paths: list[str]) -> None:
    text_paths = [name for name in paths if is_public_text(name)]
    if not text_paths:
        return
    result = git(repository, "check-attr", "-z", "--stdin", "text", "eol",
                 input_data=b"\0".join(name.encode("utf-8") for name in text_paths) + b"\0")
    fields = result.rstrip(b"\0").split(b"\0")
    if len(fields) != len(text_paths) * 6:
        raise ValueError("incomplete Git attributes for public text")
    for name, attr, value in zip(fields[::3], fields[1::3], fields[2::3]):
        if (attr == b"text" and value != b"set") or (attr == b"eol" and value != b"lf"):
            raise ValueError(f"public text requires text eol=lf Git attributes: {name.decode('utf-8')}")


def safe_file(root: Path, name: str) -> Path:
    validate_relative_path(name)
    parts = PurePosixPath(name).parts
    path = root
    for part in parts[:-1]:
        path = path / part
        if not stat.S_ISDIR(path.lstat().st_mode) or path.is_junction():
            raise ValueError(f"non-directory or linked parent: {path}")
    path = path / parts[-1]
    info = path.lstat()
    if not stat.S_ISREG(info.st_mode) or info.st_nlink != 1:
        raise ValueError(f"non-regular or linked file: {path}")
    return path


def committed_documents(repository: Path, source_commit: str) -> dict[str, bytes]:
    """Use the commit's inventory and verify exact checkout bytes (including binary assets)."""
    validate_source_commit(repository, source_commit)
    entries = git(repository, "ls-tree", "-rz", "--full-tree", source_commit, "--",
                  "README.md", "LICENSE", "reference", DESCRIPTOR_PATH)
    documents = {}
    paths = []
    for entry in entries.split(b"\0"):
        if not entry:
            continue
        metadata, raw_name = entry.split(b"\t", 1)
        mode, kind, blob = metadata.split()
        name = raw_name.decode("utf-8")
        paths.append(name)
        if mode not in (b"100644", b"100755") or kind != b"blob":
            raise ValueError(f"unsupported source entry: {name}")
        data = safe_file(repository, name).read_bytes()
        actual = hashlib.sha1(f"blob {len(data)}\0".encode("ascii") + data, usedforsecurity=False).hexdigest()
        if actual != blob.decode("ascii"):
            raise ValueError(f"checkout bytes differ from source commit: {name}")
        if is_public_text(name):
            validate_text(name, data)
        if name != DESCRIPTOR_PATH:
            documents[name] = data
    validate_inventory(paths)
    validate_text_attributes(repository, paths)
    if not {"README.md", "LICENSE", DESCRIPTOR_PATH}.issubset(paths) or not any(
        name.startswith("reference/") for name in documents
    ):
        raise ValueError("source commit is missing the required public document tree or descriptor")
    return documents


def copy_documents(root: Path, documents: dict[str, bytes]) -> None:
    for name, data in documents.items():
        target = root / name
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_bytes(data)


def validate_document_bytes(root: Path, documents: dict[str, bytes]) -> None:
    reference = root / "reference"
    if reference.is_symlink() or reference.is_junction() or not reference.is_dir():
        raise ValueError("missing or linked public reference directory")
    expected_directories = {parent.as_posix() for name in documents
                            for parent in PurePosixPath(name).parents if parent.as_posix() != "."}
    actual_directories = {"reference"}
    actual = {"README.md", "LICENSE"}
    for path in reference.rglob("*"):
        if path.is_symlink() or path.is_junction():
            raise ValueError(f"linked public entry: {path}")
        if path.is_dir():
            actual_directories.add(path.relative_to(root).as_posix())
        else:
            actual.add(path.relative_to(root).as_posix())
    if actual != documents.keys():
        raise ValueError(f"public document inventory differs: missing={sorted(documents.keys() - actual)}, "
                         f"unexpected={sorted(actual - documents.keys())}")
    if actual_directories != expected_directories:
        raise ValueError("public document directory inventory differs from source commit")
    validate_inventory(sorted(actual | actual_directories))
    for name, data in documents.items():
        if safe_file(root, name).read_bytes() != data:
            raise ValueError(f"public document differs from source commit: {name}")


class HtmlNavigation(HTMLParser):
    def __init__(self):
        super().__init__(convert_charrefs=True)
        self.anchors = []
        self.links = []

    def handle_starttag(self, tag, attrs):
        values = dict(attrs)
        if values.get("id"):
            self.anchors.append(values["id"])
        if tag == "a" and values.get("name"):
            self.anchors.append(values["name"])
        for attribute in ("href", "src"):
            if values.get(attribute) is not None:
                self.links.append(values[attribute])


def heading_slug(text: str) -> str:
    return "".join(
        "-" if char == " " else char
        for char in text.lower()
        if char in " -_" or unicodedata.category(char)[0] in "LMN"
    )


def parse_markdown(text: str) -> tuple[set[str], list[str]]:
    parser = MarkdownIt("commonmark", {"html": True}).enable("table")
    # Inspect unsafe URLs too; the renderer normally drops their link tokens.
    parser.validateLink = lambda _: True
    environment = {}
    tokens = parser.parse(text, environment)
    links = [ref["href"] for ref in environment.get("references", {}).values()]
    anchors = set()
    slugs = Counter()
    html = HtmlNavigation()

    def visit(token):
        if token.type == "link_open":
            links.append(token.attrGet("href"))
        elif token.type == "image":
            links.append(token.attrGet("src"))
        elif token.type in ("html_inline", "html_block"):
            html.feed(token.content)
        for child in token.children or []:
            visit(child)

    for previous, token in zip([None, *tokens], tokens):
        visit(token)
        if previous is not None and previous.type == "heading_open":
            heading = "".join(child.content for child in token.children or []
                              if child.type in ("text", "code_inline", "image"))
            base = heading_slug(heading)
            slug = base
            while slug in anchors:
                slugs[base] += 1
                slug = f"{base}-{slugs[base]}"
            anchors.add(slug)
    html.close()
    anchors.update(html.anchors)
    links.extend(html.links)
    return anchors, links


def validate_link(source: str, link: str, files: set[str], anchors: dict[str, set[str]]) -> None:
    try:
        url = urlsplit(link)
        if url.scheme in ("http", "https") and url.netloc:
            return
        if url.scheme == "mailto" and url.path:
            return
        if url.scheme or url.netloc or link.startswith("/"):
            raise ValueError("absolute or unsupported URL")
        path = unquote(url.path, errors="strict")
        fragment = unquote(url.fragment, errors="strict")
        if "\\" in path or path.startswith("/") or ":" in path:
            raise ValueError("unsafe local link")
        # Normalize one component at a time so temporary escapes cannot re-enter the root.
        parts = list(PurePosixPath(source).parent.parts)
        for part in path.split("/"):
            if part == "..":
                if not parts:
                    raise ValueError("link escapes archive root")
                parts.pop()
            elif part not in ("", "."):
                parts.append(part)
        target = "/".join(parts) if path else source
        if target not in files:
            raise ValueError(f"missing or case-mismatched file: {target}")
        if fragment and fragment not in anchors.get(target, set()):
            raise ValueError(f"missing anchor: {target}#{fragment}")
    except (ValueError, UnicodeError) as error:
        raise ValueError(f"{source}: invalid link {link!r}: {error}") from error


def validate_offline_links(root: Path, files: set[str]) -> None:
    parsed = {}
    for name in sorted(files):
        if name == "README.md" or (name.startswith("reference/") and name.endswith(".md")):
            parsed[name] = parse_markdown(validate_text(name, safe_file(root, name).read_bytes()))
    anchors = {name: result[0] for name, result in parsed.items()}
    for name, (_, links) in parsed.items():
        for link in links:
            validate_link(name, link, files, anchors)
