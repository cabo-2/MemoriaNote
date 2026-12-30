from __future__ import annotations

import importlib.util
import io
import json
import os
import shutil
import stat
import sys
import tarfile
import tempfile
import unittest
import zipfile
from pathlib import Path
from unittest import mock


SCRIPTS_DIRECTORY = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(SCRIPTS_DIRECTORY))
from test_release_documents import create_document_fixture, run_git


def load_script(module_name: str, file_name: str):
    path = SCRIPTS_DIRECTORY / file_name
    spec = importlib.util.spec_from_file_location(module_name, path)
    if spec is None or spec.loader is None:
        raise RuntimeError(f"Cannot load script: {path}")
    module = importlib.util.module_from_spec(spec)
    sys.modules[spec.name] = module
    spec.loader.exec_module(module)
    return module


VERIFY = load_script("verify_release_artifacts", "verify-release-artifacts.py")
PACKAGE = load_script("package_release_for_verification", "package-release.py")


def native_executable_header(rid: str) -> bytes:
    header = bytearray(512)
    if rid == "linux-x64":
        header[:6] = b"\x7fELF\x02\x01"
        header[18:20] = (0x3E).to_bytes(2, "little")
    else:
        header[:2] = b"MZ"
        header[0x3C:0x40] = (0x80).to_bytes(4, "little")
        header[0x80:0x84] = b"PE\0\0"
        header[0x84:0x86] = (0x8664).to_bytes(2, "little")
    return bytes(header)


class PackageFixture:
    def __init__(
        self,
        root: Path,
        rid: str = "linux-x64",
        deployment_kind: str = "self-contained",
        repository: Path | None = None,
    ) -> None:
        self.root = root
        self.repository = repository or root / "repository"
        self.source_commit = (run_git(repository, "rev-parse", "HEAD").strip()
                              if repository else create_document_fixture(self.repository))
        self.rid = rid
        self.deployment_kind = deployment_kind
        self.tag = "v0.0.0"
        self.version = "0.0.0"
        self.release = root / self.tag
        self.publish = self.release / "publish" / rid
        self.publish.mkdir(parents=True)
        executable_name = "mn" if rid == "linux-x64" else "mn.exe"
        self.executable = self.publish / executable_name
        for name in VERIFY.required_publish_files(rid, deployment_kind):
            path = self.publish / name
            path.write_bytes(f"fixture:{name}\n".encode("utf-8"))
        if deployment_kind == "native-aot":
            self.executable.write_bytes(native_executable_header(rid))
        if rid == "linux-x64":
            self.executable.chmod(0o755)
        self.license = root / "LICENSE"
        self.license.write_text("license\n", encoding="utf-8")
        self.archive_root = f"mn-{self.tag}-{rid}"
        self.archive = self.release / PACKAGE.archive_name(self.tag, rid)
        documents = PACKAGE.committed_documents(self.repository, self.source_commit)
        manifest = PACKAGE.create_manifest(
            tag=self.tag, source_commit=self.source_commit, rid=rid, deployment_kind=deployment_kind,
            compatibility=PACKAGE.load_compatibility(self.repository, PACKAGE.load_schema(self.repository)),
        )
        with tempfile.TemporaryDirectory() as directory:
            entries = PACKAGE.stage_archive(
                publish_directory=self.publish, executable=self.executable,
                archive_root=self.archive_root, staging=Path(directory), documents=documents,
                manifest=manifest,
            )
            if rid == "linux-x64":
                PACKAGE.create_tar_gz(self.archive, entries)
            else:
                PACKAGE.create_zip(self.archive, entries)
        self.digest = PACKAGE.sha256(self.archive)
        self.checksum_file = self.release / "SHA256SUMS"
        self.checksum_file.write_text(
            f"{self.digest}  {self.archive.name}\n",
            encoding="utf-8",
            newline="\n",
        )
        self.result_file = self.release / "package-results.json"
        self.publish_log = self.release / f"publish-{rid}.log"
        self.publish_log.write_text("exit_code: 0\n", encoding="utf-8")
        self.write_results()

    def write_results(self, **artifact_overrides) -> None:
        artifact = {
            "rid": self.rid,
            "deployment_kind": self.deployment_kind,
            "publish_directory": str(self.publish.resolve()),
            "executable": str(self.executable.resolve()),
            "publish_log": str(self.publish_log.resolve()),
            "warnings": [],
            "archive": str(self.archive.resolve()),
            "archive_root": self.archive_root,
            "sha256": self.digest,
            "version_check": "executed",
        }
        artifact.update(artifact_overrides)
        result = {
            "schema_version": 3,
            "source_commit": self.source_commit,
            "tag": self.tag,
            "version": self.version,
            "deployment_kind": self.deployment_kind,
            "output_directory": str(self.release.resolve()),
            "checksum_file": str(self.checksum_file.resolve()),
            "result_file": str(self.result_file.resolve()),
            "artifacts": [artifact],
        }
        self.result_file.write_text(
            json.dumps(result, indent=2) + "\n",
            encoding="utf-8",
            newline="\n",
        )


class VersionContractTests(unittest.TestCase):
    def test_expected_version_accepts_three_numeric_components(self) -> None:
        VERIFY.validate_expected_version("0.0.0")
        VERIFY.validate_expected_version("12.34.56")

    def test_expected_version_rejects_non_release_versions(self) -> None:
        for version in ("v0.2.0", "0.2", "0.2.0-dev", "00.2.0", "0.02.0"):
            with self.subTest(version=version):
                with self.assertRaises(VERIFY.VerificationError):
                    VERIFY.validate_expected_version(version)


class ProcessContractTests(unittest.TestCase):
    def test_run_command_keeps_raw_standard_streams(self) -> None:
        with tempfile.TemporaryDirectory() as directory:
            script = Path(directory) / "streams.py"
            script.write_text(
                "import sys\n"
                "sys.stdout.buffer.write('日本語'.encode('utf-8'))\n"
                "sys.stderr.buffer.write(b'diagnostic')\n"
                "raise SystemExit(4)\n",
                encoding="utf-8",
            )
            result = VERIFY.run_command(
                executable=Path(sys.executable),
                arguments=(str(script),),
                working_directory=Path(directory),
                environment=os.environ.copy(),
                timeout_seconds=5,
            )

            self.assertEqual(result.exit_code, 4)
            self.assertEqual(result.standard_output, "日本語".encode("utf-8"))
            self.assertEqual(result.standard_error, b"diagnostic")

    def test_command_failure_contains_command_and_both_streams(self) -> None:
        result = VERIFY.CommandResult(("mn", "bad"), 2, b"out", b"error")

        with self.assertRaisesRegex(
            VERIFY.VerificationError,
            "returned exit code 2; expected 0",
        ) as caught:
            VERIFY.require_exit_code(result, 0)

        self.assertIn("mn bad", str(caught.exception))
        self.assertIn("out", str(caught.exception))
        self.assertIn("error", str(caught.exception))


class CompletionContractTests(unittest.TestCase):
    def test_candidate_response_requires_complete_strict_frame(self) -> None:
        result = VERIFY.CommandResult(
            ("mn", "completion", "candidates"),
            0,
            b"mn-completion-candidates\t1\n"
            b"candidate\tnotebook\tnotes%20%E6%97%A5%E6%9C%AC.mnote\t"
            b"notes%20%E6%97%A5%E6%9C%AC.mnote\t\n"
            b"end\t1\n",
            b"",
        )

        candidates = VERIFY.require_completion_response(result)

        self.assertEqual(
            candidates,
            [("notebook", "notes 日本.mnote", "notes 日本.mnote", "")],
        )

    def test_candidate_response_rejects_lowercase_percent_encoding(self) -> None:
        result = VERIFY.CommandResult(
            ("mn", "completion", "candidates"),
            0,
            b"mn-completion-candidates\t1\n"
            b"candidate\tnotebook\tbad%2fvalue\tbad\t\n"
            b"end\t1\n",
            b"",
        )

        with self.assertRaisesRegex(
            VERIFY.VerificationError,
            "invalid percent encoding",
        ):
            VERIFY.require_completion_response(result)

    def test_candidate_response_rejects_terminal_count_mismatch(self) -> None:
        result = VERIFY.CommandResult(
            ("mn", "completion", "candidates"),
            0,
            b"mn-completion-candidates\t1\nend\t1\n",
            b"",
        )

        with self.assertRaisesRegex(
            VERIFY.VerificationError,
            "terminal count",
        ):
            VERIFY.require_completion_response(result)

    def test_powershell_script_requires_text_and_deadline_contract(self) -> None:
        result = VERIFY.CommandResult(
            ("mn", "completion", "powershell"),
            0,
            b"# Generated by `mn completion powershell`. Do not edit.\n"
            b"if ($PSVersionTable.PSVersion -ge [version]'7.6') {\n"
            b"$__mnCompletionQueryDeadline = $null\n"
            b"Register-ArgumentCompleter `\n"
            b"        -Native `\n"
            b"[System.Management.Automation.CompletionCompleters]::CompleteFilename\n"
            b"[System.Management.Automation.CompletionCompleters]::CompleteCommand\n"
            b"mn-completion-candidates`t1\n"
            b"}\n",
            b"",
        )

        script = VERIFY.require_powershell_completion_script(result, None)

        self.assertEqual(script, result.standard_output)

    def test_powershell_script_rejects_wrong_deadline(self) -> None:
        result = VERIFY.CommandResult(
            ("mn", "completion", "powershell", "--query-deadline-ms", "500"),
            0,
            b"# Generated by `mn completion powershell`. Do not edit.\n"
            b"if ($PSVersionTable.PSVersion -ge [version]'7.6') {\n"
            b"$__mnCompletionQueryDeadline = $null\n"
            b"Register-ArgumentCompleter `\n"
            b"        -Native `\n"
            b"[System.Management.Automation.CompletionCompleters]::CompleteFilename\n"
            b"[System.Management.Automation.CompletionCompleters]::CompleteCommand\n"
            b"mn-completion-candidates`t1\n"
            b"}\n",
            b"",
        )

        with self.assertRaisesRegex(
            VERIFY.VerificationError,
            "expected deadline",
        ):
            VERIFY.require_powershell_completion_script(result, 500)

    def test_cross_shell_completion_preserves_provider_semantics(self) -> None:
        scenario = VERIFY.CrossShellCompletionScenario(
            "unsafe-page",
            ("mn", "edit", "Other"),
            "mn edit Other",
            "page-name",
        )
        value = "Other $x 'quote' [draft]* 日本"
        provider_candidates = [("page-name", value, value, "")]

        VERIFY.require_cross_shell_completion_conformance(
            scenario=scenario,
            provider_candidates=provider_candidates,
            zsh_candidates=[VERIFY.ZshCompletionCandidate(value, value)],
            powershell_candidates=[
                {
                    "completionText": "--help",
                    "listItemText": "--help",
                    "resultType": "ParameterName",
                    "toolTip": "Show help information.",
                },
                {
                    "completionText": "'Other $x ''quote'' [draft]* 日本'",
                    "listItemText": value,
                    "resultType": "ParameterValue",
                    "toolTip": value,
                }
            ],
        )

    def test_cross_shell_completion_rejects_changed_order(self) -> None:
        scenario = VERIFY.CrossShellCompletionScenario(
            "tags",
            ("mn", "tags", "list", ""),
            "mn tags list ",
            "tag-pattern",
        )
        provider_candidates = [
            ("tag-pattern", "active", "active", ""),
            ("tag-pattern", "review", "review", ""),
        ]

        with self.assertRaisesRegex(
            VERIFY.VerificationError,
            "zsh completion did not preserve",
        ):
            VERIFY.require_cross_shell_completion_conformance(
                scenario=scenario,
                provider_candidates=provider_candidates,
                zsh_candidates=[
                    VERIFY.ZshCompletionCandidate("review", "review"),
                    VERIFY.ZshCompletionCandidate("active", "active"),
                ],
                powershell_candidates=[],
            )

    def test_cross_shell_completion_rejects_powershell_changed_order(self) -> None:
        scenario = VERIFY.CrossShellCompletionScenario(
            "tags",
            ("mn", "tags", "list", ""),
            "mn tags list ",
            "tag-pattern",
        )
        provider_candidates = [
            ("tag-pattern", "active", "active", ""),
            ("tag-pattern", "review", "review", ""),
        ]

        with self.assertRaisesRegex(
            VERIFY.VerificationError,
            "PowerShell completion did not preserve",
        ):
            VERIFY.require_cross_shell_completion_conformance(
                scenario=scenario,
                provider_candidates=provider_candidates,
                zsh_candidates=[
                    VERIFY.ZshCompletionCandidate("active", "active"),
                    VERIFY.ZshCompletionCandidate("review", "review"),
                ],
                powershell_candidates=[
                    {
                        "completionText": value,
                        "listItemText": value,
                        "resultType": "ParameterValue",
                        "toolTip": value,
                    }
                    for value in ("review", "active")
                ],
            )


class ApiV1ContractTests(unittest.TestCase):
    def test_single_document_requires_exact_envelope_and_exit(self) -> None:
        result = VERIFY.CommandResult(
            ("mn", "api", "v1", "workspace.status"),
            0,
            json.dumps(
                {
                    "format": "memorianote.cli-api",
                    "version": 1,
                    "operation": "workspace.status",
                    "outcome": "success",
                    "exitStatus": 0,
                    "data": {},
                    "warnings": [],
                },
                separators=(",", ":"),
            ).encode("utf-8")
            + b"\n",
            b"",
        )

        document = VERIFY.require_api_document(result, "workspace.status")

        self.assertEqual(document["operation"], "workspace.status")

    def test_single_document_rejects_exit_mismatch(self) -> None:
        result = VERIFY.CommandResult(
            ("mn", "api", "v1", "workspace.status"),
            2,
            b'{"format":"memorianote.cli-api","version":1,'
            b'"operation":"workspace.status","outcome":"success",'
            b'"exitStatus":0,"data":{},"warnings":[]}\n',
            b"",
        )

        with self.assertRaisesRegex(VERIFY.VerificationError, "invalid API v1 envelope"):
            VERIFY.require_api_document(result, "workspace.status")

    def test_stream_requires_sequence_and_matching_terminal(self) -> None:
        result = VERIFY.CommandResult(
            ("mn", "api", "v1", "pages.find", "term", "--stream"),
            0,
            b'{"format":"memorianote.cli-api-stream","version":1,'
            b'"operation":"pages.find","record":"item","sequence":1,'
            b'"data":{}}\n'
            b'{"format":"memorianote.cli-api-stream","version":1,'
            b'"operation":"pages.find","record":"result",'
            b'"outcome":"success","exitStatus":0,"emittedCount":1,'
            b'"hasMore":false,"warnings":[]}\n',
            b"",
        )

        items, terminal = VERIFY.require_api_stream(result, "pages.find")

        self.assertEqual(len(items), 1)
        self.assertEqual(terminal["emittedCount"], 1)

    def test_stream_rejects_missing_terminal(self) -> None:
        result = VERIFY.CommandResult(
            ("mn", "api", "v1", "pages.list", "--stream"),
            0,
            b'{"format":"memorianote.cli-api-stream","version":1,'
            b'"operation":"pages.list","record":"item","sequence":1,'
            b'"data":{}}\n',
            b"",
        )

        with self.assertRaisesRegex(VERIFY.VerificationError, "missing its terminal"):
            VERIFY.require_api_stream(result, "pages.list")


class TemporaryStateTests(unittest.TestCase):
    def test_success_removes_temporary_state(self) -> None:
        with tempfile.TemporaryDirectory() as directory:
            parent = Path(directory)

            VERIFY.execute_with_temporary_root(
                parent=parent,
                cleanup_on_failure=False,
                action=lambda root: (root / "result.txt").write_text(
                    "ok", encoding="utf-8"
                ),
            )

            self.assertEqual(list(parent.iterdir()), [])

    def test_failure_preserves_state_by_default(self) -> None:
        with tempfile.TemporaryDirectory() as directory:
            parent = Path(directory)

            def fail(root: Path) -> None:
                (root / "diagnostic.txt").write_text("keep", encoding="utf-8")
                raise VERIFY.VerificationError("scenario failed")

            with self.assertRaisesRegex(
                VERIFY.VerificationError,
                "Temporary verification state preserved",
            ):
                VERIFY.execute_with_temporary_root(
                    parent=parent,
                    cleanup_on_failure=False,
                    action=fail,
                )

            children = list(parent.iterdir())
            self.assertEqual(len(children), 1)
            self.assertTrue((children[0] / "diagnostic.txt").is_file())

    def test_cleanup_on_failure_removes_state(self) -> None:
        with tempfile.TemporaryDirectory() as directory:
            parent = Path(directory)

            with self.assertRaisesRegex(VERIFY.VerificationError, "failed"):
                VERIFY.execute_with_temporary_root(
                    parent=parent,
                    cleanup_on_failure=True,
                    action=lambda root: (_ for _ in ()).throw(
                        VERIFY.VerificationError("failed")
                    ),
                )

            self.assertEqual(list(parent.iterdir()), [])


class PackageContractTests(unittest.TestCase):
    def test_package_is_checked_extracted_and_smoked_twice(self) -> None:
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            native_rid = "win-x64" if os.name == "nt" else "linux-x64"
            fixture = PackageFixture(root, rid=native_rid)
            smoke_calls = []

            def fake_smoke(
                executable,
                rid,
                deployment_kind,
                version,
                smoke_root,
                timeout,
            ):
                smoke_calls.append(
                    (executable, rid, deployment_kind, version, smoke_root, timeout)
                )
                VERIFY.validate_published_layout(executable, rid, deployment_kind)

            verification_root = root / "verification"
            verification_root.mkdir()
            with mock.patch.object(VERIFY, "verify_manifest_independence") as independence:
                VERIFY.verify_package(
                    package_results=fixture.result_file,
                    publish_executable=fixture.executable,
                    rid=fixture.rid,
                    deployment_kind=fixture.deployment_kind,
                    expected_version=fixture.version,
                    root=verification_root,
                    timeout_seconds=7,
                    smoke_runner=fake_smoke,
                    repository_root=fixture.repository,
                )
            independence.assert_called_once()

            self.assertEqual(len(smoke_calls), 2)
            self.assertTrue(os.path.samefile(smoke_calls[0][0], fixture.executable))
            extracted = smoke_calls[1][0]
            self.assertTrue(extracted.is_file())
            self.assertIn("archive extraction", str(extracted))
            self.assertEqual(
                smoke_calls[1][1:4],
                (native_rid, "self-contained", "0.0.0"),
            )
            if native_rid == "linux-x64":
                self.assertNotEqual(extracted.stat().st_mode & 0o111, 0)
            else:
                self.assertTrue((extracted.parent / "hostpolicy.dll").is_file())

    def test_windows_zip_layout_is_inspected_and_extracted(self) -> None:
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            fixture = PackageFixture(root, rid="win-x64")
            artifact = VERIFY.read_package_artifact(
                package_results=fixture.result_file,
                rid=fixture.rid,
                deployment_kind=fixture.deployment_kind,
                expected_version=fixture.version,
                publish_executable=fixture.executable,
            )

            VERIFY.verify_checksum(artifact)
            members = VERIFY.inspect_archive(artifact)
            extracted = VERIFY.extract_archive(
                artifact,
                members,
                root / "extracted",
            )

            self.assertTrue((extracted / "mn.exe").is_file())
            self.assertTrue((extracted / "hostpolicy.dll").is_file())
            self.assertTrue((extracted / "e_sqlite3.dll").is_file())

    def test_explicit_executable_must_match_package_results(self) -> None:
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            fixture = PackageFixture(root)
            other = root / "other-mn"
            other.write_bytes(b"other")

            with self.assertRaisesRegex(
                VERIFY.VerificationError,
                "does not match package results",
            ):
                VERIFY.read_package_artifact(
                    package_results=fixture.result_file,
                    rid=fixture.rid,
                    deployment_kind=fixture.deployment_kind,
                    expected_version=fixture.version,
                    publish_executable=other,
                )

    def test_checksum_mismatch_is_rejected(self) -> None:
        with tempfile.TemporaryDirectory() as directory:
            fixture = PackageFixture(Path(directory))
            artifact = VERIFY.read_package_artifact(
                package_results=fixture.result_file,
                rid=fixture.rid,
                deployment_kind=fixture.deployment_kind,
                expected_version=fixture.version,
                publish_executable=fixture.executable,
            )
            fixture.archive.write_bytes(fixture.archive.read_bytes() + b"changed")

            with self.assertRaisesRegex(VERIFY.VerificationError, "SHA-256"):
                VERIFY.verify_checksum(artifact)

    def test_package_version_mismatch_is_rejected(self) -> None:
        with tempfile.TemporaryDirectory() as directory:
            fixture = PackageFixture(Path(directory))

            with self.assertRaisesRegex(VERIFY.VerificationError, "version/tag"):
                VERIFY.read_package_artifact(
                    package_results=fixture.result_file,
                    rid=fixture.rid,
                    deployment_kind=fixture.deployment_kind,
                    expected_version="1.2.3",
                    publish_executable=fixture.executable,
                )

    def test_native_aot_packages_use_native_layouts_for_both_rids(self) -> None:
        for rid in ("linux-x64", "win-x64"):
            with self.subTest(rid=rid), tempfile.TemporaryDirectory() as directory:
                root = Path(directory)
                fixture = PackageFixture(
                    root,
                    rid=rid,
                    deployment_kind="native-aot",
                )
                artifact = VERIFY.read_package_artifact(
                    package_results=fixture.result_file,
                    rid=rid,
                    deployment_kind="native-aot",
                    expected_version=fixture.version,
                    publish_executable=fixture.executable,
                )

                VERIFY.validate_published_layout(
                    fixture.executable,
                    rid,
                    "native-aot",
                )
                members = VERIFY.inspect_archive(artifact)
                extracted = VERIFY.extract_archive(
                    artifact,
                    members,
                    root / "native extracted",
                )
                executable = extracted / ("mn" if rid == "linux-x64" else "mn.exe")
                VERIFY.validate_published_layout(executable, rid, "native-aot")

    def test_native_aot_package_with_publish_warnings_is_rejected(self) -> None:
        with tempfile.TemporaryDirectory() as directory:
            fixture = PackageFixture(
                Path(directory),
                deployment_kind="native-aot",
            )
            fixture.write_results(warnings=["warning IL3050: dynamic code"])

            with self.assertRaisesRegex(
                VERIFY.VerificationError,
                "contains publish warnings",
            ):
                VERIFY.read_package_artifact(
                    package_results=fixture.result_file,
                    rid=fixture.rid,
                    deployment_kind=fixture.deployment_kind,
                    expected_version=fixture.version,
                    publish_executable=fixture.executable,
                )

    def test_downloaded_distribution_pair_matches_source_and_rejects_tampering(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            linux = PackageFixture(root / "linux", "linux-x64", "native-aot")
            windows = PackageFixture(root / "windows", "win-x64", "native-aot", linux.repository)
            download = root / "download"
            download.mkdir()
            for fixture in (linux, windows):
                shutil.copyfile(fixture.archive, download / fixture.archive.name)
            options = dict(directory=download, tag=linux.tag, source_commit=linux.source_commit,
                           repository_root=linux.repository)
            VERIFY.verify_distribution_pair(**options, root=root / "verified")
            extracted = root / "verified/win-x64" / windows.archive_root
            for name, content, diagnostic in (
                ("README.md", b"changed documentation\n", "differs from source"),
                ("release-manifest.json", b"{}\n", "manifest"),
            ):
                path = extracted / name
                original = path.read_bytes()
                path.write_bytes(content)
                entries = PACKAGE.collect_archive_entries(
                    publish_directory=extracted, license_path=None,
                    archive_root=windows.archive_root, executable=extracted / "mn.exe",
                )
                PACKAGE.create_zip(download / windows.archive.name, entries)
                with self.subTest(name=name), self.assertRaisesRegex(ValueError, diagnostic):
                    VERIFY.verify_distribution_pair(**options, root=root / ("tampered-" + name))
                path.write_bytes(original)

    def test_archive_case_collision_is_rejected_before_extraction(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            fixture = PackageFixture(root, rid="win-x64")
            artifact = VERIFY.read_package_artifact(
                package_results=fixture.result_file, rid=fixture.rid,
                deployment_kind=fixture.deployment_kind, expected_version=fixture.version,
                publish_executable=fixture.executable,
            )
            with zipfile.ZipFile(fixture.archive, "a") as archive:
                info = zipfile.ZipInfo(f"{fixture.archive_root}/readme.md", PACKAGE.ZIP_TIMESTAMP)
                info.create_system = 3
                info.external_attr = (stat.S_IFREG | 0o644) << 16
                archive.writestr(info, b"conflicting")
            with self.assertRaisesRegex(VERIFY.VerificationError, "case collision"):
                VERIFY.inspect_archive(artifact)


class ArchiveSafetyTests(unittest.TestCase):
    def test_tar_path_traversal_is_rejected(self) -> None:
        with tempfile.TemporaryDirectory() as directory:
            archive_path = Path(directory) / "unsafe.tar.gz"
            with tarfile.open(archive_path, "w:gz") as archive:
                info = tarfile.TarInfo("root/../outside")
                info.size = 1
                archive.addfile(info, io.BytesIO(b"x"))

            with self.assertRaisesRegex(VERIFY.VerificationError, "unsafe path"):
                VERIFY.inspect_tar_archive(archive_path, "root")

    def test_non_normalized_archive_path_is_rejected(self) -> None:
        with tempfile.TemporaryDirectory() as directory:
            archive_path = Path(directory) / "unsafe.zip"
            with zipfile.ZipFile(archive_path, "w") as archive:
                archive.writestr("root//file", b"x")

            with self.assertRaisesRegex(
                VERIFY.VerificationError,
                "non-normalized path",
            ):
                VERIFY.inspect_zip_archive(archive_path, "root")

    def test_tar_symbolic_link_is_rejected(self) -> None:
        with tempfile.TemporaryDirectory() as directory:
            archive_path = Path(directory) / "link.tar.gz"
            with tarfile.open(archive_path, "w:gz") as archive:
                info = tarfile.TarInfo("root/link")
                info.type = tarfile.SYMTYPE
                info.linkname = "target"
                archive.addfile(info)

            with self.assertRaisesRegex(
                VERIFY.VerificationError,
                "symbolic or hard link",
            ):
                VERIFY.inspect_tar_archive(archive_path, "root")

    def test_zip_symbolic_link_is_rejected(self) -> None:
        with tempfile.TemporaryDirectory() as directory:
            archive_path = Path(directory) / "link.zip"
            with zipfile.ZipFile(archive_path, "w") as archive:
                info = zipfile.ZipInfo("root/link")
                info.create_system = 3
                info.external_attr = (stat.S_IFLNK | 0o777) << 16
                archive.writestr(info, b"target")

            with self.assertRaisesRegex(VERIFY.VerificationError, "symbolic link"):
                VERIFY.inspect_zip_archive(archive_path, "root")


class BackupManifestTests(unittest.TestCase):
    def test_backup_creator_version_is_checked(self) -> None:
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / "backup.zip"
            with zipfile.ZipFile(path, "w") as archive:
                archive.writestr(
                    "manifest.json",
                    json.dumps({"createdBy": {"version": "0.2.0"}}),
                )

            VERIFY.verify_backup_version(path, "0.2.0")
            with self.assertRaisesRegex(
                VERIFY.VerificationError,
                "expected '1.0.0'",
            ):
                VERIFY.verify_backup_version(path, "1.0.0")


if __name__ == "__main__":
    unittest.main()
