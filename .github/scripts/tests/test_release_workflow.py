from __future__ import annotations

import unittest
from pathlib import Path


WORKFLOW_PATH = Path(__file__).resolve().parents[2] / "workflows" / "release.yml"


class ReleaseWorkflowContractTests(unittest.TestCase):
    def test_linux_package_job_installs_zsh_before_artifact_verification(self) -> None:
        workflow = WORKFLOW_PATH.read_text(encoding="utf-8")
        package_start = workflow.index("\n  package:\n")
        package_end = workflow.index("\n  finalize:\n", package_start)
        package_job = workflow[package_start:package_end]

        install_step = """      - name: Install zsh for artifact verification
        if: runner.os == 'Linux'
        run: sudo apt-get update && sudo apt-get install --yes zsh
"""
        verify_step = (
            "      - name: Verify publish directory and clean archive extraction\n"
        )

        self.assertIn(install_step, package_job)
        self.assertIn(verify_step, package_job)
        self.assertLess(package_job.index(install_step), package_job.index(verify_step))


if __name__ == "__main__":
    unittest.main()
