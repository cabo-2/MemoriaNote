"""Small, dependency-free validation tests for the README assets."""

from pathlib import Path
import shutil
import tempfile
import unittest
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from export_brand import BRAND
from sample_notebook import check_file
from verify import REPOSITORY, verify_brand, verify_gif, verify_png, verify_readme_links, verify_svg


class VerifyTests(unittest.TestCase):
    def test_tracked_brand_assets(self):
        verify_brand()

    def test_readme_links_in_repository_and_clean_distribution_layout(self):
        verify_readme_links()
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            for name in ("README.md", "LICENSE"):
                shutil.copyfile(REPOSITORY / name, root / name)
            shutil.copytree(REPOSITORY / "reference", root / "reference")
            verify_readme_links(root)

    def test_readme_links_reject_incorrect_case_fragment_and_external_images(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            reference = root / "reference"
            reference.mkdir()
            (reference / "guide.md").write_text("# Get started\n", encoding="utf-8")
            readme = root / "README.md"
            readme.write_text("[Guide](reference/guide.md#get-started)\n", encoding="utf-8")
            verify_readme_links(root)
            for link in ("[Guide](Reference/guide.md)", "[Guide](reference/Guide.md)",
                         "[Guide](reference/guide.md#missing)", "![Logo](https://example.invalid/logo.svg)"):
                with self.subTest(link=link):
                    readme.write_text(link, encoding="utf-8")
                    with self.assertRaises(ValueError):
                        verify_readme_links(root)

    def test_wrong_png_size_and_truncation_are_rejected(self):
        asset = BRAND / "png" / "memoria-note-mark-16.png"
        with self.assertRaises(ValueError):
            verify_png(asset, 32)
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / "truncated.png"
            path.write_bytes(asset.read_bytes()[:24])
            with self.assertRaises(ValueError):
                verify_png(path, 16)

    def test_external_svg_resource_is_rejected(self):
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / "invalid.svg"
            path.write_text('<svg xmlns="http://www.w3.org/2000/svg" width="128" height="128" '
                            'viewBox="0 0 128 128"><path fill="url(https://example.invalid/a)"/></svg>')
            with self.assertRaises(ValueError):
                verify_svg(path, square=True)

    def test_invalid_gif_is_rejected(self):
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / "invalid.gif"
            path.write_bytes(b"GIF89a" + b"\x00" * 12 + b";")
            with self.assertRaises(ValueError):
                verify_gif(path)

    def test_sample_sidecar_and_size_limit(self):
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / "sample.mnote"
            path.write_bytes(b"SQLite format 3\x00")
            check_file(path)
            sidecar = path.with_name(path.name + "-wal")
            sidecar.touch()
            with self.assertRaises(ValueError):
                check_file(path)
            sidecar.unlink()
            with path.open("ab") as stream:
                stream.truncate(256 * 1024 + 1)
            with self.assertRaises(ValueError):
                check_file(path)


if __name__ == "__main__":
    unittest.main()
