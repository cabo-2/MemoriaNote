"""Verify sample content and published image assets without rendering dependencies."""

import argparse
from pathlib import Path
import struct
import xml.etree.ElementTree as ET

from export_brand import BRAND, SIZES, VARIANTS
from sample_notebook import verify_sample

MAX_GIF_BYTES = 3 * 1024 * 1024
SVG_NS = "{http://www.w3.org/2000/svg}"
PNG_SIGNATURE = b"\x89PNG\r\n\x1a\n"
PNG_END = b"\x00\x00\x00\x00IEND\xaeB`\x82"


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


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--executable", type=Path, required=True)
    parser.add_argument("--sample", type=Path, required=True)
    parser.add_argument("--demo", type=Path, help="Also check a generated GIF's signature and size")
    args = parser.parse_args()
    try:
        ids = verify_sample(args.executable.resolve(strict=True), args.sample.absolute())
        verify_brand()
        if args.demo:
            verify_gif(args.demo)
    except (OSError, ValueError, RuntimeError, ET.ParseError) as error:
        parser.exit(1, f"Error: {error}\n")
    print(f"Verified sample ({args.sample.stat().st_size:,} bytes), {len(ids)} pages, and brand assets.")
    if args.demo:
        print(f"Verified GIF ({args.demo.stat().st_size:,} bytes).")


if __name__ == "__main__":
    main()
