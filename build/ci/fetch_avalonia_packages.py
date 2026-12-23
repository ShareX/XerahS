#!/usr/bin/env python3
"""Download the ShareX Avalonia NuGet packages into build/nuget.

The packages come from the ShareX/Avalonia fork and are not on nuget.org. NuGet.config lists
build/nuget as a source, so run this once before the first restore:

    python3 build/ci/fetch_avalonia_packages.py

The archive is checked against a pinned SHA-256. Standard library only.
"""

from __future__ import annotations

import argparse
import hashlib
import io
import json
import sys
import time
import urllib.request
import zipfile
from pathlib import Path, PurePosixPath

VERSION = "12.1.7-sharex.2"
SHA256 = "eb8484ff27255a9ca2ac8d9193f50a77e57551c45faeaea6f99947cd4dc9e769"
URL = f"https://github.com/ShareX/Avalonia/releases/download/{VERSION}/sharex-avalonia-{VERSION}.zip"

DESTINATION = Path(__file__).resolve().parents[1] / "nuget"
MARKER = ".fetched"
ATTEMPTS = 3


def download(url: str) -> bytes:
    for attempt in range(1, ATTEMPTS + 1):
        try:
            with urllib.request.urlopen(url, timeout=60) as response:
                return response.read()
        except OSError as error:
            if attempt == ATTEMPTS:
                raise SystemExit(f"Could not download {url}: {error}") from error
            time.sleep(2 * attempt)
    raise AssertionError("unreachable")


def install(archive: bytes, destination: Path, expected_sha256: str) -> list[str]:
    actual = hashlib.sha256(archive).hexdigest()
    if actual != expected_sha256:
        raise SystemExit(f"Package archive has SHA-256 {actual}, expected {expected_sha256}.")

    with zipfile.ZipFile(io.BytesIO(archive)) as package_zip:
        names = package_zip.namelist()
        for name in names:
            if PurePosixPath(name).name != name or "\\" in name or not name.endswith(".nupkg"):
                raise SystemExit(f"Unexpected entry in the package archive: {name}")

        destination.mkdir(parents=True, exist_ok=True)
        for old_package in destination.glob("*.nupkg"):
            old_package.unlink()
        package_zip.extractall(destination)

    (destination / MARKER).write_text(expected_sha256 + "\n", encoding="utf-8")
    return names


def is_current(destination: Path, expected_sha256: str) -> bool:
    marker = destination / MARKER
    return (
        marker.is_file()
        and marker.read_text(encoding="utf-8").strip() == expected_sha256
        and any(destination.glob("*.nupkg"))
    )


def flatpak_source(destination: str) -> dict[str, object]:
    """The same archive as an offline source for a Flatpak manifest."""
    return {"type": "archive", "url": URL, "sha256": SHA256, "strip-components": 0, "dest": destination}


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--flatpak-source", metavar="DEST", help="print the Flatpak source entry and exit")
    args = parser.parse_args()

    if args.flatpak_source:
        print(json.dumps(flatpak_source(args.flatpak_source)))
        return 0

    if is_current(DESTINATION, SHA256):
        print(f"ShareX Avalonia {VERSION} packages are already in {DESTINATION}.")
        return 0

    names = install(download(URL), DESTINATION, SHA256)
    print(f"Unpacked {len(names)} ShareX Avalonia {VERSION} packages into {DESTINATION}.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
