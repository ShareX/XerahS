#!/usr/bin/env python3
"""commit-msg check for the app version prefix.

An app commit starts with "[vX.Y.Z] [Type] ...". When the prefix is present, X.Y.Z must equal the
<Version> in the staged root Directory.Build.props. Commits without a version prefix (shared
library, submodule, automation, merges) are not checked: the prefix is opt-in because those
commits do not carry the app version.
"""

from __future__ import annotations

import re
import subprocess
import sys

PREFIX = re.compile(r"^\[v(\d+\.\d+\.\d+)\](?: \[[A-Za-z][A-Za-z ]*\])? ?\S")
VERSIONED = re.compile(r"^\[v\d")
SKIP = re.compile(r"^(Merge |Revert |fixup! |squash! |amend! )")
VERSION = re.compile(r"<Version>([^<]+)</Version>")


def staged_version() -> str | None:
    for spec in (":Directory.Build.props", "HEAD:Directory.Build.props"):
        shown = subprocess.run(["git", "show", spec], capture_output=True, text=True)
        if shown.returncode == 0 and (match := VERSION.search(shown.stdout)):
            return match.group(1).strip()
    return None


def check(subject: str, version: str | None) -> str | None:
    if SKIP.match(subject) or not VERSIONED.match(subject):
        return None
    match = PREFIX.match(subject)
    if not match:
        return "version prefix must look like '[vX.Y.Z] [Type] Description'"
    if version and match.group(1) != version:
        return f"commit says v{match.group(1)} but Directory.Build.props is {version}; bump the version or fix the prefix"
    return None


def main(argv: list[str]) -> int:
    if len(argv) != 1:
        print("usage: check-commit-message.py <commit-message-file>", file=sys.stderr)
        return 2
    with open(argv[0], encoding="utf-8", errors="replace") as handle:
        subject = next((line.rstrip("\n") for line in handle if not line.startswith("#")), "")
    problem = check(subject, staged_version())
    if problem:
        print(f"commit-msg: {problem}", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
