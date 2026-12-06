#!/usr/bin/env python3
"""Repository rules that used to live in agent instruction prose.

Every rule here is mechanical, so it is checked instead of written down. Run it before
finishing a change:

    python3 build/ci/check_repo_rules.py

A rule that has a known, accepted exception lists that exception in ALLOWED_* below, with the
reason. A new violation fails; an exception whose violation is gone also fails, so the list
cannot go stale. Standard library only.
"""

from __future__ import annotations

import argparse
import re
import subprocess
import sys
from pathlib import Path

WINDOWS_TFM = "net11.0-windows10.0.26100.0"
DESKTOP_TFMS = {"net11.0", WINDOWS_TFM}

# path -> why this existing violation is accepted
ALLOWED_REACTIVEUI = {
    "src/desktop/core/XerahS.ViewModels/XerahS.ViewModels.csproj": "view models use ReactiveUI.Binding",
    "Directory.Packages.props": "central version for the entry above",
}
ALLOWED_REFLECTION_BINDING = {
    "src/desktop/app/XerahS.UI/Views/MainWindow.axaml": "TreeViewItem setters bind to the item, not the view model",
}
# path -> why this existing use of Windows-only code outside XerahS.Platform.* is accepted
ALLOWED_WINDOWS_CODE = {
    "src/desktop/core/XerahS.Core/Diagnostics/DiagnosticsSystemInfo.cs": "registry reads for diagnostics, behind OperatingSystem.IsWindows()",
    "src/desktop/app/XerahS.App/StartupFailureReporter.cs": "MessageBoxW to report a startup failure before the UI exists",
    "src/desktop/app/XerahS.RegionCapture/Platform/Windows/NativeWindowService.cs": "Windows-only window service inside the region capture project",
    "src/desktop/app/XerahS.RegionCapture/UI/OverlayWindow.ColorSampler.cs": "GetDC/GetPixel color sampling behind #if WINDOWS",
    "src/desktop/app/XerahS.UI/Services/IdleMemoryTrimmer.cs": "per-OS idle memory trim: kernel32 on Windows, libSystem on macOS",
}
ALLOWED_ROOT_MARKDOWN = {"AGENTS.md", "CLAUDE.md", "CONTRIBUTING.md", "KNOWN_ISSUES.md", "README.md"}

# Layers that must stay free of Windows-only code (everything under XerahS.Platform.* may use it).
PLATFORM_NEUTRAL_GLOBS = (
    "src/desktop/core/**/*.cs",
    "src/desktop/plugins/**/*.cs",
    "src/desktop/app/**/*.cs",
    "src/desktop/cli/**/*.cs",
    "src/desktop/tools/**/*.cs",
)
WINDOWS_ONLY_CODE = re.compile(
    r"\bNative(?:Methods|Constants|Enums|Structs)\b"
    r"|^\s*using\s+System\.Windows\.Forms\b"
    r"|^\s*using\s+Microsoft\.Win32\b"
    r'|(?:DllImport|LibraryImport)\(\s*"(?:user32|kernel32|gdi32|shell32|dwmapi|ntdll|advapi32|ole32|shcore|comctl32|winmm|psapi)',
    re.IGNORECASE,
)

INSTRUCTION_MARKDOWN_GLOBS = (
    "AGENTS.md",
    "CLAUDE.md",
    ".ai/**/*.md",
    ".cursor/rules/*.mdc",
    "developers/guidelines/*.md",
    "developers/lessons-learnt/*.md",
)
SHIM_FILES = ("CLAUDE.md", ".cursorrules", ".github/copilot-instructions.md", ".ai/instructions.md")
SHIM_MAX_BYTES = 300

SKIA_FAMILY = re.compile(r'<PackageVersion\s+Include="(SkiaSharp(?:\.NativeAssets\.[A-Za-z0-9]+)?)"\s+Version="([^"]+)"')
LINK = re.compile(r"\[[^\]]*\]\(([^)\s]+)\)")


def read(root: Path, relative: str) -> str:
    return (root / relative).read_text(encoding="utf-8")


def tracked(root: Path, *patterns: str) -> list[str]:
    """Tracked files matching git pathspecs; falls back to a glob when not in a git checkout."""
    try:
        out = subprocess.run(
            ["git", "-C", str(root), "ls-files", "-z", "--", *patterns],
            check=True, capture_output=True,
        ).stdout.decode("utf-8", "replace")
        return [p for p in out.split("\0") if p and (root / p).is_file()]
    except (OSError, subprocess.CalledProcessError):
        found: set[str] = set()
        for pattern in patterns:
            glob = pattern.replace(":(glob)", "")
            if "/" not in glob:
                glob = "**/" + glob  # a bare git pathspec such as *.csproj matches at any depth
            found.update(str(p.relative_to(root)) for p in root.glob(glob) if p.is_file())
        return sorted(found)


def line_of(text: str, index: int) -> int:
    return text.count("\n", 0, index) + 1


def strip_xml_comments(text: str) -> str:
    return re.sub(r"<!--.*?-->", lambda m: "\n" * m.group(0).count("\n"), text, flags=re.DOTALL)


def check_warnings_as_errors(root: Path) -> list[str]:
    problems: list[str] = []
    if "<TreatWarningsAsErrors>true</TreatWarningsAsErrors>" not in strip_xml_comments(read(root, "Directory.Build.props")):
        problems.append("Directory.Build.props: TreatWarningsAsErrors must stay true")
    for path in tracked(root, "*.csproj", "*.props", "*.targets"):
        text = strip_xml_comments(read(root, path))
        for match in re.finditer(r"<TreatWarningsAsErrors>\s*false\s*</TreatWarningsAsErrors>", text, re.IGNORECASE):
            if path.startswith(("src/desktop/", "src/platform/", "tests/", "Directory.")):
                problems.append(f"{path}:{line_of(text, match.start())}: TreatWarningsAsErrors must not be turned off")
    return problems


def check_target_frameworks(root: Path) -> list[str]:
    problems: list[str] = []
    for path in tracked(root, "*.csproj", "*.props", "*.targets"):
        if not path.startswith(("src/desktop/", "src/platform/", "tests/", "plugins/", "build/", "Directory.")):
            continue
        text = read(root, path)
        for match in re.finditer(r"<TargetPlatformVersion", text):
            problems.append(f"{path}:{line_of(text, match.start())}: use the explicit TFM {WINDOWS_TFM}, not TargetPlatformVersion")
        for match in re.finditer(r"<TargetFrameworks?[^>]*>([^<]*)<", text):
            for tfm in (t.strip() for t in match.group(1).split(";")):
                if tfm.startswith("net") and not tfm.startswith("$") and tfm not in DESKTOP_TFMS:
                    if path.startswith(("src/desktop/", "src/platform/", "tests/")):
                        problems.append(f"{path}:{line_of(text, match.start())}: target framework {tfm} is not one of {sorted(DESKTOP_TFMS)}")
    return problems


def check_central_packages(root: Path) -> list[str]:
    problems: list[str] = []
    props = read(root, "Directory.Packages.props")
    versions = {name: version for name, version in SKIA_FAMILY.findall(props)}
    if not versions:
        problems.append("Directory.Packages.props: no SkiaSharp entries found")
    elif len(set(versions.values())) != 1:
        problems.append(f"Directory.Packages.props: SkiaSharp packages must share one version, found {versions}")
    if "2.88.9" in props:
        problems.append("Directory.Packages.props: legacy SkiaSharp 2.88.9 pin")
    for path in tracked(root, "*.csproj"):
        if path.startswith(("src/mobile", "ShareX.ImageEditor/", "Omacut/")):
            continue
        text = read(root, path)
        for match in re.finditer(r"<PackageReference\s+[^>]*\bVersion=", text):
            problems.append(f"{path}:{line_of(text, match.start())}: inline package Version; use central package management")
    return problems


def check_platform_isolation(root: Path) -> list[str]:
    problems: list[str] = []
    for path in tracked(root, *(":(glob)" + g for g in PLATFORM_NEUTRAL_GLOBS)):
        if "/XerahS.Platform." in path or "/obj/" in path or path in ALLOWED_WINDOWS_CODE:
            continue
        for number, line in enumerate(read(root, path).splitlines(), 1):
            if line.lstrip().startswith(("//", "*", "///")):
                continue
            if WINDOWS_ONLY_CODE.search(line):
                problems.append(f"{path}:{number}: Windows-only code outside XerahS.Platform.*; move the native code into XerahS.Platform.Windows and call it through an interface")
    return problems


def check_avalonia_conventions(root: Path) -> list[str]:
    problems: list[str] = []
    for path in tracked(root, "*.csproj", "*.props"):
        text = read(root, path)
        if re.search(r"Avalonia\.ReactiveUI|Avalonia\.Diagnostics", text):
            problems.append(f"{path}: Avalonia.ReactiveUI / Avalonia.Diagnostics are not used here (see AvaloniaUI.DiagnosticsSupport)")
        if re.search(r'"ReactiveUI', text) and path not in ALLOWED_REACTIVEUI:
            problems.append(f"{path}: ReactiveUI is not used here; use CommunityToolkit.Mvvm")
    for path in tracked(root, "src/desktop/**/*.axaml"):
        text = read(root, path)
        for match in re.finditer(r"<ContextMenu\b|\.ContextMenu>", text):
            problems.append(f"{path}:{line_of(text, match.start())}: use ContextFlyout + MenuFlyout, not ContextMenu")
        if "{ReflectionBinding" in text and path not in ALLOWED_REFLECTION_BINDING:
            problems.append(f"{path}: ReflectionBinding; use compiled bindings")
    return problems


def check_stale_allowlists(root: Path) -> list[str]:
    problems: list[str] = []
    for path in ALLOWED_REACTIVEUI:
        if not (root / path).is_file() or "ReactiveUI" not in read(root, path):
            problems.append(f"{path}: no longer uses ReactiveUI; remove it from ALLOWED_REACTIVEUI")
    for path in ALLOWED_WINDOWS_CODE:
        if not (root / path).is_file() or not any(WINDOWS_ONLY_CODE.search(line) for line in read(root, path).splitlines()):
            problems.append(f"{path}: no longer uses Windows-only code; remove it from ALLOWED_WINDOWS_CODE")
    for path in ALLOWED_REFLECTION_BINDING:
        if not (root / path).is_file() or "{ReflectionBinding" not in read(root, path):
            problems.append(f"{path}: no longer uses ReflectionBinding; remove it from ALLOWED_REFLECTION_BINDING")
    return problems


def check_avalonia_table(root: Path) -> list[str]:
    match = re.search(r'<PackageVersion\s+Include="Avalonia"\s+Version="([^"]+)"', read(root, "Directory.Packages.props"))
    if not match:
        return ["Directory.Packages.props: no Avalonia package version"]
    if match.group(1) not in read(root, "AGENTS.md"):
        return [f"AGENTS.md: Avalonia fork table does not mention the shipped package version {match.group(1)}; update it with the version change"]
    return []


def check_instruction_links(root: Path) -> list[str]:
    problems: list[str] = []
    files = tracked(root, *(":(glob)" + g for g in INSTRUCTION_MARKDOWN_GLOBS))
    for path in files:
        text = read(root, path)
        for match in LINK.finditer(text):
            target = match.group(1).split("#")[0]
            if not target or "://" in target or target.startswith(("mailto:", "/")):
                continue
            if not (root / path).parent.joinpath(target).resolve().exists():
                problems.append(f"{path}:{line_of(text, match.start())}: broken link {match.group(1)}")
    return problems


def check_shims_and_skills(root: Path) -> list[str]:
    problems: list[str] = []
    for path in SHIM_FILES:
        if not (root / path).is_file():
            continue
        text = read(root, path)
        if len(text.encode("utf-8")) > SHIM_MAX_BYTES or "AGENTS.md" not in text:
            problems.append(f"{path}: compatibility files must be a short pointer to AGENTS.md")
    for path in tracked(root, ".ai/skills/*/SKILL.md"):
        text = read(root, path)
        front = re.match(r"---\n(.*?)\n---\n", text, re.DOTALL)
        folder = Path(path).parent.name
        if not front:
            problems.append(f"{path}: missing frontmatter")
            continue
        name = re.search(r"^name:\s*(\S+)", front.group(1), re.MULTILINE)
        if not name or name.group(1) != folder:
            problems.append(f"{path}: frontmatter name must equal the folder name {folder}")
        if not re.search(r"^description:\s*\S", front.group(1), re.MULTILINE):
            problems.append(f"{path}: missing description")
    return problems


def check_root_markdown(root: Path) -> list[str]:
    extra = sorted(p for p in tracked(root, "*") if "/" not in p and p.lower().endswith(".md") and p not in ALLOWED_ROOT_MARKDOWN)
    return [f"{name}: new Markdown file in the repository root; put it under docs/technical or developers/" for name in extra]


CHECKS = (
    check_warnings_as_errors,
    check_target_frameworks,
    check_central_packages,
    check_platform_isolation,
    check_avalonia_conventions,
    check_stale_allowlists,
    check_avalonia_table,
    check_instruction_links,
    check_shims_and_skills,
    check_root_markdown,
)


def run(root: Path) -> list[str]:
    problems: list[str] = []
    for check in CHECKS:
        problems.extend(check(root))
    return problems


def main(argv: list[str]) -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    parser.add_argument("--repo-root", default=".", help="Repository root (default: current directory).")
    root = Path(parser.parse_args(argv).repo_root).resolve()
    problems = run(root)
    for problem in problems:
        print(problem)
    print(f"check_repo_rules: {len(problems)} problem(s)")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
