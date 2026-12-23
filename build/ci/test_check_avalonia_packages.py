#!/usr/bin/env python3
"""Tests for fetch_avalonia_packages.py; no download required."""

import hashlib
import io
import re
import tempfile
import unittest
import zipfile
from pathlib import Path

import fetch_avalonia_packages as fetch

REPO_ROOT = Path(__file__).resolve().parents[2]


def make_archive(*names: str) -> bytes:
    buffer = io.BytesIO()
    with zipfile.ZipFile(buffer, "w") as archive:
        for name in names:
            archive.writestr(name, b"package")
    return buffer.getvalue()


class FetchAvaloniaPackagesTests(unittest.TestCase):
    def setUp(self):
        temp_dir = tempfile.TemporaryDirectory()
        self.addCleanup(temp_dir.cleanup)
        self.destination = Path(temp_dir.name) / "nuget"

    def test_replaces_old_packages_and_marks_the_version(self):
        self.destination.mkdir()
        (self.destination / "Avalonia.old.nupkg").write_bytes(b"old")
        archive = make_archive("Avalonia.new.nupkg")
        sha256 = hashlib.sha256(archive).hexdigest()

        fetch.install(archive, self.destination, sha256)

        self.assertEqual([p.name for p in self.destination.glob("*.nupkg")], ["Avalonia.new.nupkg"])
        self.assertTrue(fetch.is_current(self.destination, sha256))
        self.assertFalse(fetch.is_current(self.destination, "0" * 64))

    def test_wrong_hash_changes_nothing(self):
        with self.assertRaises(SystemExit):
            fetch.install(make_archive("Avalonia.new.nupkg"), self.destination, "0" * 64)
        self.assertFalse(self.destination.exists())

    def test_rejects_paths_outside_the_folder(self):
        for name in ("../Avalonia.nupkg", "folder/Avalonia.nupkg", "run.sh"):
            archive = make_archive(name)
            with self.subTest(name), self.assertRaises(SystemExit):
                fetch.install(archive, self.destination, hashlib.sha256(archive).hexdigest())

    def test_version_matches_directory_packages_props(self):
        props = (REPO_ROOT / "Directory.Packages.props").read_text(encoding="utf-8")
        versions = set(re.findall(r'Version="([^"]*-sharex\.[^"]*)"', props))
        self.assertEqual(versions, {fetch.VERSION})


if __name__ == "__main__":
    unittest.main()
