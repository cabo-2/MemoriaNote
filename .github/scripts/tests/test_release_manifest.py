from __future__ import annotations

import copy
import sys
import tempfile
import unittest
from pathlib import Path

SCRIPTS = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(SCRIPTS))
import release_manifest as manifest

REPOSITORY = SCRIPTS.parents[1]


class ReleaseManifestTests(unittest.TestCase):
    def setUp(self):
        self.schema = manifest.load_schema(REPOSITORY)
        self.compatibility = manifest.load_compatibility(REPOSITORY, self.schema)
        self.expected = manifest.create_manifest(
            tag="v1.0.0", source_commit="0123456789abcdef0123456789abcdef01234567",
            rid="linux-x64", deployment_kind="native-aot", compatibility=self.compatibility,
        )

    def test_public_fixtures_and_deterministic_generation(self):
        examples = REPOSITORY / "reference/release/examples"
        valid = examples / "valid/release-manifest.json"
        self.assertEqual(manifest.json_bytes(self.expected), valid.read_bytes())
        manifest.validate_schema(manifest.read_json(valid), self.schema, "fixture")
        for invalid in (examples / "invalid").glob("*.json"):
            with self.subTest(invalid=invalid), self.assertRaises(ValueError):
                manifest.validate_schema(manifest.read_json(invalid), self.schema, "fixture")

    def test_closed_schema_rejects_invalid_values(self):
        mutations = [
            lambda value: value.pop("product"),
            lambda value: value["product"].update(host="local"),
            lambda value: value.update(manifestVersion=1.0),
            lambda value: value["product"].update(sourceCommit="abc"),
            lambda value: value["product"].update(sourceCommit="a" * 40 + "\n"),
            lambda value: value["product"].update(tag="v1.0.0\n"),
            lambda value: value["product"].update(tag="v01.0.0"),
            lambda value: value["artifact"].update(rid="osx-x64"),
            lambda value: value["compatibility"]["completion"].update(adapters=["zsh", "zsh"]),
        ]
        for mutate in mutations:
            value = copy.deepcopy(self.expected)
            mutate(value)
            with self.assertRaises(ValueError):
                manifest.validate_schema(value, self.schema, "fixture")

    def test_windows_only_changes_artifact_group(self):
        windows = manifest.create_manifest(
            tag="v1.0.0", source_commit=self.expected["product"]["sourceCommit"],
            rid="win-x64", deployment_kind="native-aot", compatibility=self.compatibility,
        )
        manifest.validate_schema(windows, self.schema, "fixture")
        self.assertEqual(windows.pop("artifact"), {
            "rid": "win-x64", "deploymentKind": "native-aot",
            "archiveName": "mn-v1.0.0-win-x64.zip", "archiveRoot": "mn-v1.0.0-win-x64",
            "executable": "mn.exe",
        })
        expected = self.expected.copy()
        expected.pop("artifact")
        self.assertEqual(windows, expected)

    def test_json_reader_rejects_duplicate_keys_and_nonfinite_values(self):
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / "sample.json"
            for data in (b'{"x":1,"x":2}', b'{"x":NaN}', b'\xef\xbb\xbf{}'):
                path.write_bytes(data)
                with self.assertRaises(ValueError):
                    manifest.read_json(path)
