"""Record actual zsh completion and render a README animation on Linux."""

import argparse
import json
from pathlib import Path
import tempfile

from record_terminal import capture
from terminal_image import replay, verify_animation, write_gif
from verify import verify_gif


def render(executable, sample, output, review_dir=None):
    if output.suffix.lower() != ".gif":
        raise ValueError("Output must be a GIF file")
    if output.resolve() == sample.resolve():
        raise ValueError("Output cannot replace the input notebook")
    recording = capture(executable, sample)
    frames, screenshots = replay(recording)
    output.parent.mkdir(parents=True, exist_ok=True)
    # Keep an existing animation intact if capture, encoding or the size check fails.
    with tempfile.TemporaryDirectory(prefix=".mn-demo-", dir=output.parent) as directory:
        staged = Path(directory) / "demo.gif"
        write_gif(frames, screenshots, staged)
        verify_gif(staged)
        verify_animation(staged, recording["durationMs"])
        staged.replace(output)
    if review_dir is not None:
        review_dir.mkdir(parents=True, exist_ok=True)
        (review_dir / "recording.json").write_text(json.dumps(recording, indent=2) + "\n", encoding="utf-8")
        for scene, image in screenshots.items():
            image.save(review_dir / f"{scene}.png")
    print(f"Rendered {output} ({output.stat().st_size:,} bytes, {recording['durationMs'] / 1000:.2f} s)")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--executable", type=Path, required=True)
    parser.add_argument("--sample", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--review-dir", type=Path, help="Save terminal events and four scene screenshots")
    args = parser.parse_args()
    try:
        render(args.executable.resolve(strict=True), args.sample.absolute(), args.output.absolute(),
               args.review_dir.absolute() if args.review_dir else None)
    except (OSError, ValueError, RuntimeError) as error:
        parser.exit(1, f"Error: {error}\n")


if __name__ == "__main__":
    main()
