from __future__ import annotations

import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

SCRIPTS = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(SCRIPTS))
import release_documents as documents
import release_manifest as manifest

REPOSITORY = SCRIPTS.parents[1]


def create_document_fixture(root: Path) -> str:
    """A committed, small public tree shared by package and verifier tests."""
    root.mkdir(parents=True, exist_ok=True)
    files = {"LICENSE", "README.md", *manifest.DOCUMENTATION.values(), manifest.SCHEMA_PATH,
             manifest.DESCRIPTOR_PATH}
    for name in files:
        target = root / name
        target.parent.mkdir(parents=True, exist_ok=True)
        if name in (manifest.SCHEMA_PATH, manifest.DESCRIPTOR_PATH):
            shutil.copyfile(REPOSITORY / name, target)
        else:
            target.write_bytes(b"# Fixture\n")
    (root / ".gitattributes").write_bytes(b"* text eol=lf\n")
    if not (root / ".git").exists():
        run_git(root, "init")
        run_git(root, "config", "user.name", "Release Test")
        run_git(root, "config", "user.email", "release@example.invalid")
    run_git(root, "add", ".")
    run_git(root, "commit", "-m", "fixture")
    return run_git(root, "rev-parse", "HEAD").strip()


def run_git(root, *args):
    return subprocess.run(("git", *args), cwd=root, check=True, capture_output=True, text=True).stdout


class PublicDocumentTests(unittest.TestCase):
    def test_committed_inventory_ignores_untracked_and_checks_bytes(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            source = root / "source"
            commit = create_document_fixture(source)
            (source / "reference/untracked.md").write_bytes(b"private")
            with self.assertRaisesRegex(ValueError, "does not match checkout HEAD"):
                documents.committed_documents(source, "0" * 40)
            inventory = documents.committed_documents(source, commit)
            self.assertNotIn("reference/untracked.md", inventory)
            self.assertNotIn(manifest.DESCRIPTOR_PATH, inventory)
            stage = root / "stage"
            documents.copy_documents(stage, inventory)
            documents.validate_document_bytes(stage, inventory)
            (stage / "README.md").write_bytes(b"changed")
            with self.assertRaisesRegex(ValueError, "differs from source"):
                documents.validate_document_bytes(stage, inventory)
            (source / "README.md").write_bytes(b"changed")
            with self.assertRaisesRegex(ValueError, "clean tracked working tree"):
                documents.committed_documents(source, commit)

    def test_public_text_and_case_collision(self):
        for data in (b"\xef\xbb\xbftext", b"line\r\n", b"\xff"):
            with self.assertRaises(ValueError):
                documents.validate_text("README.md", data)
        with self.assertRaisesRegex(ValueError, "case collision"):
            documents.validate_inventory(["reference/A/file", "reference/a/other"])
        for name in ("reference/NUL.txt", "reference/a:stream", "reference/../file"):
            with self.assertRaises(ValueError):
                documents.validate_inventory([name])

    def test_offline_links_cover_markdown_fragments_images_and_examples(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            (root / "reference").mkdir()
            (root / "reference/guide.md").write_text(
                '# Café `API`\n# Café `API`\n<a name="stable"></a>\n', encoding="utf-8", newline="\n")
            (root / "reference/data.json").write_bytes(b"{}\n")
            (root / "reference/mark.png").write_bytes(b"image")
            files = {"README.md", "reference/guide.md", "reference/data.json", "reference/mark.png"}
            readme = root / "README.md"
            readme.write_text(
                '[guide](reference/guide.md#caf%C3%A9-api-1) [stable][ref]\n'
                '![image](reference/mark.png) [schema](reference/data.json)\n'
                '[ref]: reference/guide.md#stable\n\n'
                '`[ignored](missing)`\n```markdown\n[ignored](missing)\n```\n'
                '[web](https://example.com/path)\n', encoding="utf-8", newline="\n")
            documents.validate_offline_links(root, files)
            for link in ("reference/Guide.md", "reference/guide.md#missing", "../outside",
                         "/absolute", "file:///tmp/file", "reference/", "reference/%5Cbad"):
                with self.subTest(link=link):
                    readme.write_bytes(f"[invalid]({link})\n".encode())
                    with self.assertRaisesRegex(ValueError, "invalid link"):
                        documents.validate_offline_links(root, files)

    def test_repository_links(self):
        files = set(documents.git(REPOSITORY, "ls-files", "-z", "--", "README.md", "LICENSE", "reference").decode("utf-8").split("\0")) - {""}
        documents.validate_offline_links(REPOSITORY, files)
