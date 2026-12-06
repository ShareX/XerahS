#!/usr/bin/env python3
"""Each rule in check_repo_rules.py must fail on a violation, and the real repository must pass."""

from __future__ import annotations

import shutil
import tempfile
import unittest
from pathlib import Path

import check_repo_rules as rules

REPO_ROOT = Path(__file__).resolve().parents[2]

GOOD = {
    "Directory.Build.props": "<Project><PropertyGroup><TreatWarningsAsErrors>true</TreatWarningsAsErrors></PropertyGroup></Project>",
    "Directory.Packages.props": (
        '<Project><ItemGroup><PackageVersion Include="Avalonia" Version="1.2.3" />'
        '<PackageVersion Include="SkiaSharp" Version="4.0.0" />'
        '<PackageVersion Include="SkiaSharp.NativeAssets.Linux" Version="4.0.0" /></ItemGroup></Project>'
    ),
    "AGENTS.md": "Avalonia 1.2.3\n",
    "CLAUDE.md": "See AGENTS.md\n",
    "src/desktop/app/A/A.csproj": "<Project><PropertyGroup><TargetFramework>net11.0</TargetFramework></PropertyGroup></Project>",
    "src/desktop/core/Core/Thing.cs": "class Thing {}\n",
    "src/desktop/app/A/View.axaml": "<UserControl />\n",
    ".ai/skills/demo/SKILL.md": "---\nname: demo\ndescription: Demo.\n---\nbody\n",
}


class RepoRulesTests(unittest.TestCase):
    def setUp(self) -> None:
        self._originals: dict[str, dict[str, str]] = {}
        # The accepted-exception lists describe the real repository, not the synthetic trees below.
        for name in ("ALLOWED_REACTIVEUI", "ALLOWED_REFLECTION_BINDING", "ALLOWED_WINDOWS_CODE"):
            original = getattr(rules, name)
            self._originals[name] = original
            setattr(rules, name, {})
            self.addCleanup(setattr, rules, name, original)

    def make(self, **changes: str | None) -> Path:
        root = Path(tempfile.mkdtemp(prefix="repo-rules-"))
        self.addCleanup(shutil.rmtree, root, True)
        files = dict(GOOD)
        files.update(changes)
        for relative, text in files.items():
            if text is None:
                continue
            path = root / relative
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_text(text, encoding="utf-8")
        return root

    def failing(self, files: dict[str, str | None], expected: str) -> None:
        root = self.make(**files)
        found = rules.run(root)
        self.assertTrue(any(expected in p for p in found), f"expected {expected!r} in {found}")

    def test_good_tree_passes(self) -> None:
        self.assertEqual(rules.run(self.make()), [])

    def test_real_repository_passes(self) -> None:
        for name, original in self._originals.items():
            setattr(rules, name, original)
        self.assertEqual(rules.run(REPO_ROOT), [])

    def test_warnings_as_errors(self) -> None:
        self.failing({"Directory.Build.props": "<Project/>"}, "TreatWarningsAsErrors")

    def test_bare_windows_tfm(self) -> None:
        self.failing({"src/desktop/app/A/A.csproj": "<Project><TargetFramework>net11.0-windows</TargetFramework></Project>"}, "not one of")

    def test_target_platform_version(self) -> None:
        self.failing({"src/desktop/app/A/A.csproj": "<Project><TargetPlatformVersion>10.0</TargetPlatformVersion></Project>"}, "TargetPlatformVersion")

    def test_skia_versions_differ(self) -> None:
        props = GOOD["Directory.Packages.props"].replace('Linux" Version="4.0.0"', 'Linux" Version="3.0.0"')
        self.failing({"Directory.Packages.props": props}, "share one version")

    def test_inline_package_version(self) -> None:
        self.failing({"src/desktop/app/A/A.csproj": '<Project><ItemGroup><PackageReference Include="X" Version="1.0" /></ItemGroup></Project>'}, "inline package Version")

    def test_windows_code_in_core(self) -> None:
        self.failing({"src/desktop/core/Core/Thing.cs": "using System.Windows.Forms;\n"}, "XerahS.Platform.Windows")
        self.failing({"src/desktop/core/Core/Thing.cs": "var x = NativeMethods.Foo();\n"}, "XerahS.Platform.Windows")
        self.failing({"src/desktop/core/Core/Thing.cs": '[DllImport("user32.dll")] static extern int F();\n'}, "XerahS.Platform.Windows")

    def test_libc_and_comments_are_allowed_in_core(self) -> None:
        self.assertEqual(rules.run(self.make(**{"src/desktop/core/Core/Thing.cs": '// NativeMethods\n[DllImport("libc")] static extern int F();\n'})), [])

    def test_platform_project_may_use_windows_code(self) -> None:
        self.assertEqual(rules.run(self.make(**{"src/desktop/core/XerahS.Platform.Windows/N.cs": "var x = NativeMethods.Foo();\n"})), [])

    def test_windows_code_in_app_cli_and_tools(self) -> None:
        for folder in ("app/A", "cli/C", "tools/T"):
            self.failing({f"src/desktop/{folder}/Thing.cs": "using System.Windows.Forms;\n"}, "XerahS.Platform.Windows")

    def test_library_import_and_registry_in_core(self) -> None:
        self.failing({"src/desktop/core/Core/Thing.cs": '[LibraryImport("user32")] static partial int F();\n'}, "XerahS.Platform.Windows")
        self.failing({"src/desktop/core/Core/Thing.cs": "using Microsoft.Win32;\n"}, "XerahS.Platform.Windows")

    def test_accepted_windows_code_passes_and_goes_stale(self) -> None:
        path = "src/desktop/app/A/Legacy.cs"
        rules.ALLOWED_WINDOWS_CODE = {path: "accepted"}
        self.assertEqual(rules.run(self.make(**{path: "using System.Windows.Forms;\n"})), [])
        found = rules.run(self.make(**{path: "class Clean {}\n"}))
        self.assertTrue(any("remove it from ALLOWED_WINDOWS_CODE" in p for p in found), found)

    def test_bare_windows_tfm_in_platform_project(self) -> None:
        self.failing({"src/platform/XerahS.Platform.Windows/W.csproj": "<Project><TargetFramework>net11.0-windows</TargetFramework></Project>"}, "not one of")

    def test_warnings_as_errors_commented_out_or_disabled(self) -> None:
        self.failing({"Directory.Build.props": "<Project><!-- <TreatWarningsAsErrors>true</TreatWarningsAsErrors> --></Project>"}, "TreatWarningsAsErrors")
        self.failing({"src/desktop/app/A/A.csproj": "<Project><PropertyGroup><TreatWarningsAsErrors>false</TreatWarningsAsErrors></PropertyGroup></Project>"}, "must not be turned off")

    def test_upper_case_markdown_extension_in_root(self) -> None:
        self.failing({"NOTES.MD": "x\n"}, "new Markdown file")

    def test_context_menu(self) -> None:
        self.failing({"src/desktop/app/A/View.axaml": "<Border><Border.ContextMenu><ContextMenu/></Border.ContextMenu></Border>"}, "ContextFlyout")

    def test_reflection_binding(self) -> None:
        self.failing({"src/desktop/app/A/View.axaml": '<TextBlock Text="{ReflectionBinding X}" />'}, "ReflectionBinding")

    def test_reactiveui_package(self) -> None:
        self.failing({"src/desktop/app/A/A.csproj": '<Project><ItemGroup><PackageReference Include="ReactiveUI" /></ItemGroup></Project>'}, "ReactiveUI")

    def test_avalonia_table_version(self) -> None:
        self.failing({"AGENTS.md": "no version here\n"}, "Avalonia fork table")

    def test_broken_instruction_link(self) -> None:
        self.failing({"AGENTS.md": "Avalonia 1.2.3 [x](missing.md)\n"}, "broken link")

    def test_fat_shim(self) -> None:
        self.failing({"CLAUDE.md": "See AGENTS.md\n" + "x" * 400}, "short pointer")

    def test_skill_name_mismatch(self) -> None:
        self.failing({".ai/skills/demo/SKILL.md": "---\nname: other\ndescription: d\n---\n"}, "must equal the folder name")

    def test_new_root_markdown(self) -> None:
        self.failing({"NOTES.md": "x"}, "repository root")


if __name__ == "__main__":
    unittest.main()
