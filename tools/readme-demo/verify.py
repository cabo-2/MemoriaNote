"""Verify sample content and published image assets without rendering dependencies."""

import argparse
from pathlib import Path, PurePosixPath
import re
import struct
from urllib.parse import unquote, urlsplit
import xml.etree.ElementTree as ET

from export_brand import BRAND, SIZES, VARIANTS
from sample_notebook import verify_sample

MAX_GIF_BYTES = 3 * 1024 * 1024
SVG_NS = "{http://www.w3.org/2000/svg}"
PNG_SIGNATURE = b"\x89PNG\r\n\x1a\n"
PNG_END = b"\x00\x00\x00\x00IEND\xaeB`\x82"
REPOSITORY = BRAND.parents[2]
INLINE_LINK = re.compile(r"(!?)\[[^\]\n]+\]\(([^)\s]+)\)")


def verify_svg(path, square):
    # The distributed wordmark is outlined. Only self-contained vector elements are needed.
    root = ET.parse(path).getroot()
    if root.tag != SVG_NS + "svg":
        raise ValueError(f"Invalid SVG root: {path}")
    width = int(root.attrib["width"])
    height = int(root.attrib["height"])
    if height != 128 or (square and width != height) or (not square and width <= height):
        raise ValueError(f"Unexpected SVG dimensions: {path}")
    if root.attrib["viewBox"].split() != ["0", "0", str(width), str(height)]:
        raise ValueError(f"Unexpected SVG viewBox: {path}")
    allowed = {SVG_NS + tag for tag in ("svg", "title", "g", "path", "defs", "mask")}
    ids = {element.attrib["id"] for element in root.iter() if "id" in element.attrib}
    for element in root.iter():
        if element.tag not in allowed:
            raise ValueError(f"Unexpected SVG element in {path}: {element.tag}")
        for name, value in element.attrib.items():
            if name.lower().startswith("on") or name.endswith("href") or name == "style":
                raise ValueError(f"Unexpected SVG resource or script attribute: {path}")
            if "url(" in value and not (value.startswith("url(#") and value.endswith(")")
                                         and value[5:-1] in ids):
                raise ValueError(f"Unexpected external SVG resource: {path}")


def verify_png(path, size):
    data = path.read_bytes()
    if (len(data) < 45 or data[:8] != PNG_SIGNATURE or data[8:16] != b"\x00\x00\x00\x0dIHDR"
            or struct.unpack(">II", data[16:24]) != (size, size) or not data.endswith(PNG_END)):
        raise ValueError(f"Invalid PNG signature, dimensions, or trailer: {path}")


def verify_brand(directory=BRAND):
    for variant in VARIANTS:
        verify_svg(directory / f"memoria-note-mark{variant}.svg", square=True)
        verify_svg(directory / f"memoria-note-lockup{variant}.svg", square=False)
        for size in SIZES:
            verify_png(directory / "png" / f"memoria-note-mark{variant}-{size}.png", size)


def verify_gif(path):
    if not 14 <= path.stat().st_size <= MAX_GIF_BYTES:
        raise ValueError(f"GIF is empty, truncated, or exceeds 3 MiB: {path}")
    with path.open("rb") as stream:
        header = stream.read(10)
        stream.seek(-1, 2)
        if (header[:6] not in (b"GIF87a", b"GIF89a") or not all(struct.unpack("<HH", header[6:10]))
                or stream.read(1) != b";"):
            raise ValueError(f"Invalid GIF signature, dimensions, or trailer: {path}")


def markdown_lines(path):
    """Read the prose lines used by the landing page and its linked headings."""
    fenced = False
    for line in path.read_text(encoding="utf-8").splitlines():
        if line.lstrip().startswith("```"):
            fenced = not fenced
        elif not fenced:
            yield line


def heading_fragments(path):
    fragments = set()
    for line in markdown_lines(path):
        heading = re.match(r"^#{1,6}\s+(.+?)\s*$", line)
        if heading:
            slug = re.sub(r"[^\w\s-]", "", heading.group(1).lower()).replace(" ", "-")
            fragments.add(slug)
        fragments.update(re.findall(r'<a\s+(?:name|id)="([^"]+)"', line))
    return fragments


def resolve_readme_target(root, destination):
    """Check the exact spelling of every component, including on Windows."""
    path = PurePosixPath(destination or "README.md")
    if (not path.parts or path.is_absolute() or ".." in path.parts or "\\" in destination
            or path.parts[0] not in ("README.md", "LICENSE", "reference")):
        raise ValueError(f"README link must resolve inside the published layout: {destination}")
    target = root
    for part in path.parts:
        if not target.is_dir():
            raise ValueError(f"README link is missing or has incorrect case: {destination}")
        child = next((entry for entry in target.iterdir() if entry.name == part), None)
        if child is None or child.is_symlink():
            raise ValueError(f"README link is missing or has incorrect case: {destination}")
        target = child
    if not target.is_file():
        raise ValueError(f"README link must target a file: {destination}")
    return target


def verify_readme_links(root=REPOSITORY):
    """Verify the inline links and images used by the product landing page."""
    for line in markdown_lines(root / "README.md"):
        for image, destination in INLINE_LINK.findall(line):
            parsed = urlsplit(destination)
            if parsed.scheme in ("http", "https") and not image:
                continue
            if parsed.scheme or parsed.netloc or parsed.query:
                raise ValueError(f"Expected a local README link or image: {destination}")
            target = resolve_readme_target(root, unquote(parsed.path))
            if parsed.fragment and (target.suffix != ".md"
                                    or unquote(parsed.fragment) not in heading_fragments(target)):
                raise ValueError(f"README link fragment is missing: {destination}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--executable", type=Path, required=True)
    parser.add_argument("--sample", type=Path, required=True)
    parser.add_argument("--demo", type=Path, help="Also check a generated GIF's signature and size")
    args = parser.parse_args()
    try:
        ids = verify_sample(args.executable.resolve(strict=True), args.sample.absolute())
        verify_brand()
        verify_readme_links()
        if args.demo:
            verify_gif(args.demo)
    except (OSError, ValueError, RuntimeError, ET.ParseError) as error:
        parser.exit(1, f"Error: {error}\n")
    print(f"Verified sample ({args.sample.stat().st_size:,} bytes), {len(ids)} pages, brand assets, and README links.")
    if args.demo:
        print(f"Verified GIF ({args.demo.stat().st_size:,} bytes).")


if __name__ == "__main__":
    main()
