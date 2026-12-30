"""Create the Project Lantern sample using only the public CLI API v1."""

import argparse
import os
from pathlib import Path
import sys
import tempfile

from sample_notebook import api, body_bytes, inspect_sample, isolated_environment, manifest


def create_sample(executable, output):
    if output.suffix != ".mnote":
        raise ValueError("Output must have a .mnote extension")
    if output.exists() or output.is_symlink():
        raise FileExistsError(f"Output already exists: {output}")
    output.parent.mkdir(parents=True, exist_ok=True)
    source = manifest()
    # Stage on the destination filesystem for exclusive, atomic publication.
    with tempfile.TemporaryDirectory(prefix=".mn-sample-", dir=output.parent) as directory:
        root = Path(directory)
        workspace = root / "workspace"
        workspace.mkdir()
        environment = isolated_environment(root / "state")
        name = source["notebook"]
        api(executable, workspace, environment, "notebooks.create", name)
        target = ("--notebook", name)
        for field in ("title", "description"):
            api(executable, workspace, environment, "notebooks.metadata.update",
                f"--{field}", source[field], *target)
        for page in source["pages"]:
            tags = [argument for tag in page["tags"] for argument in ("--tag", tag)]
            api(executable, workspace, environment, "pages.create", page["name"],
                "--body-stdin", *tags, *target, body=body_bytes(page))
        staged = workspace / name
        inspect_sample(executable, staged, environment)
        os.link(staged, output)
    print(f"Created {output} ({output.stat().st_size:,} bytes)")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--executable", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    try:
        create_sample(args.executable.resolve(strict=True), args.output.absolute())
    except (OSError, ValueError, RuntimeError) as error:
        parser.exit(1, f"Error: {error}\n")


if __name__ == "__main__":
    main()
