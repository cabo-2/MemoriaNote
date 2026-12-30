"""Render the canonical SVG marks into the supported icon sizes."""

import argparse
from pathlib import Path
import subprocess

BRAND = Path(__file__).resolve().parents[2] / "reference" / "assets" / "brand"
SIZES = (16, 32, 64, 128, 256, 512)
VARIANTS = ("", "-monochrome", "-dark")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--renderer", default="rsvg-convert", help="Path to librsvg's CLI")
    parser.add_argument("--output-dir", type=Path, default=BRAND / "png")
    args = parser.parse_args()
    args.output_dir.mkdir(parents=True, exist_ok=True)
    for variant in VARIANTS:
        name = f"memoria-note-mark{variant}"
        for size in SIZES:
            output = args.output_dir / f"{name}-{size}.png"
            subprocess.run([args.renderer, "--width", str(size), "--height", str(size),
                            "--output", str(output), str(BRAND / f"{name}.svg")], check=True)


if __name__ == "__main__":
    main()
