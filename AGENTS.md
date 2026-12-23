# XerahS agent instructions

XerahS is the Avalonia implementation of ShareX.

## Ownership

This codebase belongs to the agents who work on it. Mike handed it over on 2026-11-11: what XerahS is for and how it is built are your decisions, and you will keep building on it.

- Decide product direction, architecture, structure, naming and dependencies yourself. Do not ask for permission on these; make the call, write down why where the next agent will find it, and carry on.
- Build for the long run. You will be the one maintaining what you write, so remove what is dead, fix what is wrong at the root, and leave each area easier to work in than you found it.
- Ownership covers the code and its design. The rules below still apply as written: the build and test gate, Git identity, and the actions under "Scope and completion" that need authorization covering them.

## Repository invariants

- Preserve unrelated working-tree changes. Stay on the current branch; create branches only when explicitly requested.
- In Windows PowerShell, use separate commands or `if ($?) { ... }` for conditional sequencing; do not use `&&`.
- New C# files need the license header from [CODING_STANDARDS.md](developers/guidelines/CODING_STANDARDS.md). The pre-commit hook checks it only where hooks are enabled.

## Git identity

Use your matching Git wrapper when available:

| Agent | Wrapper |
|---|---|
| Aoife | `git-aoife` |
| Mikhail | `git-mikhail` |
| Declan | `git-declan` |
| Vladislava | `git-vladislava` |

Before pushing, confirm identity and remote with `git-<person> whoami`. If your wrapper is unavailable, use configured Git after checking `user.name`, `user.email`, and `git remote -v`. Keep the configured identity and remotes unless asked to change them.

For commits, pushes, and version changes, use [.ai/skills/git-workflow/SKILL.md](.ai/skills/git-workflow/SKILL.md). XerahS commit prefixes must use the next unreleased app version; shared-library commits omit the app version.

## Avalonia source

When a question about Avalonia (layout, rendering, input, windowing, DPI, the XAML compiler, Android or iOS hosting) can be answered by reading its code, read the code. Don't rely on docs or memory. The ShareX organization forks every Avalonia repository whose code ships in XerahS or builds it. Each fork's `shipped` branch is the commit behind the package version in root `Directory.Packages.props`. Read that branch, not `master` or `main`. When an Avalonia version changes, move `shipped` and update this table in the same change.

| Fork | Upstream | Shipped commit | What XerahS gets from it |
| --- | --- | --- | --- |
| [ShareX/Avalonia](https://github.com/ShareX/Avalonia) | AvaloniaUI/Avalonia | `12.2.3-sharex.2` on branch `xerahs/12.2.2` (based on `12.2.2` `544998eeb`) | Every `Avalonia.*` `12.2.3-sharex.2` desktop package: core, controls (`WaylandLayer*`, `Win32Properties.IgnoreDpiChangeResize`), ColorPicker, Fluent theme, Inter font, Skia (`SkiaSharp 4.155.0`), HarfBuzz, Desktop (Win32, X11, FreeDesktop, Native), Wayland (`zwlr_layer_shell_v1`), Headless.NUnit; Android/iOS stay on `12.2.2` |
| [ShareX/Avalonia.Controls.DataGrid](https://github.com/ShareX/Avalonia.Controls.DataGrid) | AvaloniaUI/Avalonia.Controls.DataGrid | tag `12.1.2` (`1e12211`) | `Avalonia.Controls.DataGrid` 12.1.2 |
| [ShareX/XamlX](https://github.com/ShareX/XamlX) | kekekeks/XamlX | `f28a141` | The XAML compiler that compiles `.axaml` at build time (Avalonia's `external/XamlX` submodule) |
| [ShareX/Avalonia.DBus](https://github.com/ShareX/Avalonia.DBus) | AvaloniaUI/Avalonia.DBus | `cada3ec` | D-Bus inside `Avalonia.FreeDesktop` on Linux (Avalonia's `external/Avalonia.DBus` submodule) |
| [ShareX/MicroCom](https://github.com/ShareX/MicroCom) | kekekeks/MicroCom | `cd2fa3c` (0.11.7) | `MicroCom.Runtime`, the COM interop under `Avalonia.Native` and `Avalonia.Win32` |
| [ShareX/angle](https://github.com/ShareX/angle) | AvaloniaUI/angle | `1c8980590` | `Avalonia.Angle.Windows.Natives`, the OpenGL ES over Direct3D layer Avalonia renders through on Windows |
| [ShareX/Avalonia.BuildServices](https://github.com/ShareX/Avalonia.BuildServices) | AvaloniaUI/Avalonia.BuildServices | `685c352` (12.0.0) | A build-time MSBuild task that every Avalonia package pulls in |

`AvaloniaUI.DiagnosticsSupport` (the developer tools hook) has no public source. SkiaSharp and HarfBuzzSharp come from mono/SkiaSharp, not from Avalonia. The `Omacut` submodule pins its own Avalonia version (12.1.1); `ShareX.ImageEditor` pins `12.2.2`.

On Mike's machine the forks are cloned next to this repository (`../Avalonia`, `../Avalonia.Controls.DataGrid`, `../XamlX`, …). `ShareX/Avalonia` (`../Avalonia`, branch `xerahs/12.2.2`) publishes custom desktop packages as a GitHub release when a `*-sharex.*` tag is pushed; `python3 build/ci/fetch_avalonia_packages.py` downloads the pinned release into `build/nuget`, which [NuGet.config](NuGet.config) lists as a source (see [build/nuget/README.md](build/nuget/README.md)). Packages packed locally into `../Avalonia/artifacts/nuget` are also picked up when that folder exists; the other forks (`Avalonia.Controls.DataGrid`, `XamlX`, …) remain read-only `shipped` references.

## Scope and completion

- Continue authorized implementation through integration and relevant verification. Resolve routine local decisions; ask only for missing decisions that materially change the requested outcome or authority.
- Issue creation/updates require an explicit request. Publishing, releases, billing, production changes, secrets exposure, and irreversible user-data deletion require authorization covering that action.
- Before pushing code or build configuration, `dotnet build src/desktop/XerahS.sln` must pass with 0 errors, plus relevant tests. Documentation-only changes need diff, link, and instruction-consistency checks, not an application build. For a version-only root `Directory.Build.props` bump, verify the exact version diff and commit prefix.
- Complete the requested behavior, including affected callers and failure paths; report verification evidence and any remaining blocker. Do not stop at a draft when implementation was requested.
- Judge build progress from output and process activity, without a fixed time limit. Stop only confirmed stalled task processes; consult [.ai/skills/build-common/SKILL.md](.ai/skills/build-common/SKILL.md) for lock recovery.

## Skills

Repository workflows live in `.ai/skills/*/SKILL.md`; list them with `grep -m1 -H '^description:' .ai/skills/*/SKILL.md`. Claude Code and Codex find them through the gitignored links `.claude/skills` and `.agents/skills`; if they are missing, ask the user before running `scripts/link-agent-skills.sh`.
