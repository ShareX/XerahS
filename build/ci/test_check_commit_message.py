#!/usr/bin/env python3
from __future__ import annotations

import importlib.util
import unittest
from pathlib import Path

SPEC = importlib.util.spec_from_file_location(
    "check_commit_message", Path(__file__).resolve().parents[2] / "scripts" / "check-commit-message.py")
module = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(module)


class CommitMessageTests(unittest.TestCase):
    def test_matching_version_passes(self) -> None:
        self.assertIsNone(module.check("[v0.36.2] [Fix] Something", "0.36.2"))

    def test_wrong_version_fails(self) -> None:
        self.assertIn("0.36.2", module.check("[v0.36.3] [Fix] Something", "0.36.2"))

    def test_malformed_prefix_fails(self) -> None:
        self.assertIsNotNone(module.check("[v0.36] Something", "0.36.2"))

    def test_unprefixed_and_merge_commits_are_not_checked(self) -> None:
        for subject in ("[vendor] Update", "[video] Fix", "[Fix] Library change", "Merge branch 'x'", "xerahs-bugfix: audit", "Revert \"[v9.9.9] x\""):
            self.assertIsNone(module.check(subject, "0.36.2"), subject)


if __name__ == "__main__":
    unittest.main()
