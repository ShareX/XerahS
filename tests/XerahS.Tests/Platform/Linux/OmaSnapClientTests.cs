#region License Information (GPL v3)

/*
    XerahS - The Avalonia UI implementation of ShareX
    Copyright (c) 2007-2026 ShareX Team

    This program is free software; you can redistribute it and/or
    modify it under the terms of the GNU General Public License
    as published by the Free Software Foundation; either version 2
    of the License, or (at your option) any later version.

    This program is distributed in the hope that it will be useful,
    but WITHOUT ANY WARRANTY; without even the implied warranty of
    MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
    GNU General Public License for more details.

    You should have received a copy of the GNU General Public License
    along with this program; if not, write to the Free Software
    Foundation, Inc., 51 Franklin Street, Fifth Floor, Boston, MA  02110-1301, USA.

    Optionally you can also view the license at <http://www.gnu.org/licenses/>.
*/

#endregion License Information (GPL v3)

using System.Diagnostics;
using System.Drawing;
using System.Runtime.CompilerServices;
using NUnit.Framework;
using XerahS.Platform.Abstractions;
using XerahS.Platform.Linux.Capture.OmaSnap;
using XerahS.Platform.Linux.Capture.Wayland;
using XerahS.Platform.Linux.Services;

namespace XerahS.Tests.Platform.Linux;

/// <summary>
/// OmaSnap host-mode client against tests/fixtures/fake-omasnap (XIP0088 Phase 7). Runs without a
/// display: the fake implements the contract and records its argv.
/// </summary>
[TestFixture]
[NonParallelizable]
public class OmaSnapClientTests
{
    private string _workDir = string.Empty;
    private string _runtimeDir = string.Empty;
    private string _argvFile = string.Empty;

    internal static string FakeOmaSnapPath => ResolveFakeOmaSnapPath();

    private static string ResolveFakeOmaSnapPath([CallerFilePath] string sourcePath = "")
    {
        string?[] roots =
        [
            TestContext.CurrentContext.TestDirectory,
            Path.GetDirectoryName(sourcePath),
            Environment.CurrentDirectory
        ];

        foreach (string? root in roots)
        {
            if (string.IsNullOrEmpty(root))
            {
                continue;
            }

            var directory = new DirectoryInfo(root);
            while (directory != null)
            {
                string candidate = Path.Combine(directory.FullName, "tests", "fixtures", "fake-omasnap", "omasnap");
                if (File.Exists(candidate))
                {
                    return candidate;
                }

                directory = directory.Parent;
            }
        }

        throw new FileNotFoundException("tests/fixtures/fake-omasnap/omasnap not found above the test directory.");
    }

    [SetUp]
    public void SetUp()
    {
        if (!OperatingSystem.IsLinux())
        {
            Assert.Ignore("OmaSnap host mode is Linux-only.");
        }

        _workDir = Path.Combine(Path.GetTempPath(), $"xerahs-omasnap-test-{Guid.NewGuid():N}");
        _runtimeDir = Path.Combine(_workDir, "runtime");
        Directory.CreateDirectory(_runtimeDir);
        _argvFile = Path.Combine(_workDir, "argv.txt");
        Environment.SetEnvironmentVariable("FAKE_OMASNAP_ARGV_FILE", _argvFile);
        Environment.SetEnvironmentVariable("FAKE_OMASNAP_MODE", null);
        Environment.SetEnvironmentVariable("FAKE_OMASNAP_ACTION", null);
        Environment.SetEnvironmentVariable("FAKE_OMASNAP_PID_FILE", null);
        Environment.SetEnvironmentVariable("FAKE_OMASNAP_CAPS", null);
    }

    [TearDown]
    public void TearDown()
    {
        Environment.SetEnvironmentVariable("FAKE_OMASNAP_ARGV_FILE", null);
        Environment.SetEnvironmentVariable("FAKE_OMASNAP_MODE", null);
        Environment.SetEnvironmentVariable("FAKE_OMASNAP_ACTION", null);
        Environment.SetEnvironmentVariable("FAKE_OMASNAP_PID_FILE", null);
        Environment.SetEnvironmentVariable("FAKE_OMASNAP_CAPS", null);
        try
        {
            Directory.Delete(_workDir, recursive: true);
        }
        catch
        {
        }
    }

    private OmaSnapClient CreateClient() => new(FakeOmaSnapPath, () => _runtimeDir);

    private static void SetMode(string mode) => Environment.SetEnvironmentVariable("FAKE_OMASNAP_MODE", mode);

    private List<string[]> ReadInvocations()
    {
        var invocations = new List<string[]>();
        var current = new List<string>();
        foreach (string line in File.ReadAllLines(_argvFile))
        {
            if (line == "--")
            {
                invocations.Add(current.ToArray());
                current.Clear();
            }
            else
            {
                current.Add(line);
            }
        }

        return invocations;
    }

    [Test]
    public async Task Probe_HostModeBuild_IsUsable()
    {
        OmaSnapCapabilities caps = await CreateClient().ProbeAsync();

        Assert.Multiple(() =>
        {
            Assert.That(caps.IsUsable, Is.True, caps.Describe());
            Assert.That(caps.Version, Is.EqualTo("1.22.0"));
            Assert.That(caps.Describe(), Is.EqualTo("OmaSnap 1.22.0 · Hyprland · ready"));
            Assert.That(caps.SupportsTarget(HostedCaptureTarget.Scroll), Is.True);
            Assert.That(ReadInvocations().Single(), Is.EqualTo(new[] { "--host-capabilities" }));
        });
    }

    [Test]
    public async Task Probe_StandaloneBuildWithoutHostMode_IsRejected()
    {
        SetMode("nohost");

        OmaSnapCapabilities caps = await CreateClient().ProbeAsync();

        Assert.That(caps.IsUsable, Is.False);
        Assert.That(caps.Describe(), Does.Contain("host mode"));
    }

    [TestCase("{\"schemaVersion\":1,\"ok\":true,\"version\":\"1.22.0\",\"hyprland\":true,\"extImageCopyCapture\":true,\"layerShell\":true,\"hostMode\":0}", "host mode 0")]
    [TestCase("{\"schemaVersion\":1,\"ok\":true,\"version\":\"1.22.0\",\"hyprland\":true,\"extImageCopyCapture\":false,\"layerShell\":true,\"hostMode\":1}", "ext-image-copy-capture")]
    [TestCase("{\"schemaVersion\":1,\"ok\":false,\"version\":\"1.22.0\",\"hyprland\":false,\"extImageCopyCapture\":true,\"layerShell\":true,\"hostMode\":1}", "not Hyprland")]
    public async Task Probe_MissingCapability_IsRejected(string capsJson, string expectedReason)
    {
        Environment.SetEnvironmentVariable("FAKE_OMASNAP_CAPS", capsJson);

        OmaSnapCapabilities caps = await CreateClient().ProbeAsync();

        Assert.That(caps.IsUsable, Is.False);
        Assert.That(caps.Describe(), Does.Contain(expectedReason));
    }

    [Test]
    public async Task Probe_GarbageOutput_IsRejected()
    {
        SetMode("garbage");

        OmaSnapCapabilities caps = await CreateClient().ProbeAsync();

        Assert.That(caps.IsUsable, Is.False);
        Assert.That(caps.Describe(), Does.Contain("not valid JSON"));
    }

    [Test]
    public async Task Probe_Hang_TimesOut()
    {
        SetMode("timeout");
        var stopwatch = Stopwatch.StartNew();

        OmaSnapCapabilities caps = await CreateClient().ProbeAsync();

        Assert.That(caps.IsUsable, Is.False);
        Assert.That(caps.Describe(), Does.Contain("timed out"));
        Assert.That(stopwatch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(15)));
    }

    [Test]
    public async Task Capture_Ok_ReturnsPngAndMetadata_AndReleaseDeletesIt()
    {
        HostedCaptureResult result = await CreateClient().CaptureAsync(new HostedCaptureRequest(HostedCaptureTarget.Smart));

        Assert.Multiple(() =>
        {
            Assert.That(result.IsOk, Is.True, result.Error);
            Assert.That(File.Exists(result.ImagePath), Is.True);
            Assert.That(Path.GetDirectoryName(result.ImagePath), Is.EqualTo(_runtimeDir));
            Assert.That(result.WindowClass, Is.EqualTo("firefox"));
            Assert.That(result.WindowTitle, Is.EqualTo("Example page"));
            Assert.That(result.Region, Is.EqualTo(new System.Drawing.Rectangle(120, 80, 2, 1)));
            Assert.That(result.EngineVersion, Is.EqualTo("1.22.0"));
            Assert.That(SkiaSharp.SKBitmap.Decode(result.ImagePath)?.Width, Is.EqualTo(2));
        });

        string[] argv = ReadInvocations().Single();
        Assert.That(argv[..2], Is.EqualTo(new[] { "--host", "xerahs" }));
        Assert.That(argv, Does.Contain("--output"));
        Assert.That(argv, Does.Contain("--result-json"));
        Assert.That(argv.Last(), Is.EqualTo("smart"));

        CreateClient().Release(result);
        Assert.That(Directory.GetFiles(_runtimeDir), Is.Empty, "result JSON and PNG must be cleaned up");
    }

    [Test]
    public async Task Capture_ResultOnStdout_IsAccepted()
    {
        SetMode("stdout");

        HostedCaptureResult result = await CreateClient().CaptureAsync(new HostedCaptureRequest(HostedCaptureTarget.Region));

        Assert.That(result.IsOk, Is.True, result.Error);
    }

    [Test]
    public async Task Capture_Cancelled_ReportsCancelAndLeavesNoFiles()
    {
        SetMode("cancelled");

        HostedCaptureResult result = await CreateClient().CaptureAsync(new HostedCaptureRequest(HostedCaptureTarget.Smart));

        Assert.That(result.Status, Is.EqualTo(HostedCaptureStatus.Cancelled));
        Assert.That(Directory.GetFiles(_runtimeDir), Is.Empty);
    }

    [TestCase("error", "no focused output")]
    [TestCase("garbage", "not valid JSON")]
    public async Task Capture_Failure_ReportsError(string mode, string expected)
    {
        SetMode(mode);

        HostedCaptureResult result = await CreateClient().CaptureAsync(new HostedCaptureRequest(HostedCaptureTarget.Smart));

        Assert.That(result.Status, Is.EqualTo(HostedCaptureStatus.Failed));
        Assert.That(result.Error, Does.Contain(expected));
        Assert.That(Directory.GetFiles(_runtimeDir), Is.Empty);
    }

    [Test]
    public void Capture_Cancellation_KillsProcessAndCleansUp()
    {
        SetMode("timeout");
        string pidFile = Path.Combine(_workDir, "pid");
        Environment.SetEnvironmentVariable("FAKE_OMASNAP_PID_FILE", pidFile);
        using var cts = new CancellationTokenSource();

        Task<HostedCaptureResult> capture = CreateClient().CaptureAsync(new HostedCaptureRequest(HostedCaptureTarget.Smart), cts.Token);
        SpinWait.SpinUntil(() => File.Exists(pidFile) && new FileInfo(pidFile).Length > 0, TimeSpan.FromSeconds(10));
        int pid = int.Parse(File.ReadAllText(pidFile).Trim());
        cts.Cancel();

        Assert.That(async () => await capture, Throws.InstanceOf<OperationCanceledException>());
        Assert.That(SpinWait.SpinUntil(() => !ProcessExists(pid), TimeSpan.FromSeconds(5)), Is.True, "fake omasnap must be killed");
        Assert.That(Directory.GetFiles(_runtimeDir), Is.Empty);
    }

    [Test]
    public async Task Annotate_PassesFileEditorAndOutput()
    {
        string input = Path.Combine(_workDir, "input.png");
        await File.WriteAllBytesAsync(input, [1, 2, 3]);

        HostedCaptureResult result = await CreateClient().AnnotateAsync(input, "window");

        Assert.That(result.IsOk, Is.True, result.Error);
        string[] argv = ReadInvocations().Single();
        Assert.That(argv, Is.EqualTo(new[]
        {
            "--host", "xerahs", "--file", input, "--output", result.ImagePath!,
            "--result-json", argv[7], "--editor", "window", "--no-recents"
        }));
    }

    [Test]
    public async Task Annotate_PassesMonitorAndQuickCopyFlags_AndParsesAction()
    {
        string input = Path.Combine(_workDir, "input.png");
        await File.WriteAllBytesAsync(input, [1, 2, 3]);
        Environment.SetEnvironmentVariable("FAKE_OMASNAP_ACTION", "copy");

        HostedCaptureResult result = await CreateClient().AnnotateAsync(
            input, "overlay", monitor: "DP-2", clickToCopy: true, escDiscards: true);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsOk, Is.True, result.Error);
            Assert.That(result.Action, Is.EqualTo("copy"));
            Assert.That(result.Discard, Is.False);
        });

        string[] argv = ReadInvocations().Single();
        Assert.That(argv, Does.Contain("--handoff-monitor"));
        Assert.That(argv[Array.IndexOf(argv, "--handoff-monitor") + 1], Is.EqualTo("DP-2"));
        Assert.That(argv, Does.Contain("--host-click-copy"));
        Assert.That(argv, Does.Contain("--host-esc-discards"));
    }

    [Test]
    public async Task Annotate_Discarded_ReportsCancelledWithDiscardTrue()
    {
        string input = Path.Combine(_workDir, "input.png");
        await File.WriteAllBytesAsync(input, [1, 2, 3]);
        SetMode("discarded");

        HostedCaptureResult result = await CreateClient().AnnotateAsync(input, "overlay", clickToCopy: true, escDiscards: true);

        Assert.Multiple(() =>
        {
            Assert.That(result.Status, Is.EqualTo(HostedCaptureStatus.Cancelled));
            Assert.That(result.Discard, Is.True);
            Assert.That(Directory.GetFiles(_runtimeDir), Is.Empty);
        });
    }

    [Test]
    public async Task Engine_Annotate_ResolvesMonitorFromRegionAndGatesQuickCopyOnHostModeVersion()
    {
        string input = Path.Combine(_workDir, "input.png");
        await File.WriteAllBytesAsync(input, [1, 2, 3]);

        // Stacked mixed-DPI monitors: DP-1 on top (scale 2, logical 1920x1080 at y=0),
        // HDMI-A-1 below (scale 1, logical 2560x1440 at y=1080).
        var monitors = new[]
        {
            MakeMonitor("DP-1", new Rectangle(0, 0, 1920, 1080), new Rectangle(0, 0, 3840, 2160), 2.0, true),
            MakeMonitor("HDMI-A-1", new Rectangle(0, 1080, 2560, 1440), new Rectangle(0, 2160, 2560, 1440), 1.0, false)
        };

        var facts = new LinuxDesktopFacts(IsWayland: true, IsHyprland: true, IsOmarchy: true, IsSandboxed: false, Desktop: "Hyprland");

        // Older binary (hostMode 1) must NOT receive --host-click-copy or --host-esc-discards.
        var oldProfile = new LinuxDesktopProfile(
            facts,
            () => FakeOmaSnapPath,
            (path, ct) => new OmaSnapClient(path, () => _runtimeDir).ProbeAsync(ct));
        var oldEngine = new OmaSnapCaptureEngine(
            oldProfile,
            path => new OmaSnapClient(path, () => _runtimeDir),
            () => _runtimeDir,
            monitorProvider: () => monitors,
            cursorPositionProvider: () => new Point(100, 100));

        HostedCaptureResult oldResult = await oldEngine.AnnotateAsync(input, new HostedAnnotateOptions
        {
            Editor = "overlay",
            CaptureRegion = new Rectangle(200, 1200, 400, 300),
            ClickToCopy = true,
            EscDiscards = true
        });
        Assert.That(oldResult.IsOk, Is.True, oldResult.Error);
        string[] oldArgv = ReadInvocations().Last();
        Assert.Multiple(() =>
        {
            Assert.That(oldArgv[Array.IndexOf(oldArgv, "--handoff-monitor") + 1], Is.EqualTo("HDMI-A-1"));
            Assert.That(oldArgv, Does.Not.Contain("--host-click-copy"));
            Assert.That(oldArgv, Does.Not.Contain("--host-esc-discards"));
        });

        // Newer binary (hostMode 2) receives the opt-in flags and falls back to cursor monitor when region is null.
        Environment.SetEnvironmentVariable("FAKE_OMASNAP_CAPS",
            "{\"schemaVersion\":1,\"ok\":true,\"version\":\"1.27.0\",\"hyprland\":true,\"extImageCopyCapture\":true,\"layerShell\":true,\"hostMode\":2,\"targets\":[\"smart\"],\"editor\":[\"overlay\",\"window\"],\"pin\":true}");
        var newProfile = new LinuxDesktopProfile(
            facts,
            () => FakeOmaSnapPath,
            (path, ct) => new OmaSnapClient(path, () => _runtimeDir).ProbeAsync(ct));
        var newEngine = new OmaSnapCaptureEngine(
            newProfile,
            path => new OmaSnapClient(path, () => _runtimeDir),
            () => _runtimeDir,
            monitorProvider: () => monitors,
            cursorPositionProvider: () => new Point(300, 1300));

        HostedCaptureResult newResult = await newEngine.AnnotateAsync(input, new HostedAnnotateOptions
        {
            Editor = "overlay",
            ClickToCopy = true,
            EscDiscards = true
        });
        Assert.That(newResult.IsOk, Is.True, newResult.Error);
        string[] newArgv = ReadInvocations().Last();
        Assert.Multiple(() =>
        {
            Assert.That(newArgv[Array.IndexOf(newArgv, "--handoff-monitor") + 1], Is.EqualTo("HDMI-A-1"));
            Assert.That(newArgv, Does.Contain("--host-click-copy"));
            Assert.That(newArgv, Does.Contain("--host-esc-discards"));
        });
    }

    private static LinuxMonitorSnapshot MakeMonitor(string name, Rectangle logical, Rectangle physical, double scale, bool primary) =>
        new(name, name, "", "", "", physical, logical, physical, logical, 0, 0, 0, 0, scale, 60, 0, primary, "hyprctl");

    private static bool ProcessExists(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}

[TestFixture]
public class OmaSnapArgumentsTests
{
    [TestCase(HostedCaptureTarget.Smart, "smart")]
    [TestCase(HostedCaptureTarget.Region, "--capture-region")]
    [TestCase(HostedCaptureTarget.Window, "--capture-window")]
    [TestCase(HostedCaptureTarget.Fullscreen, "--capture-fullscreen")]
    [TestCase(HostedCaptureTarget.Scroll, "--scroll")]
    public void Capture_MapsTargetToFlag(HostedCaptureTarget target, string flag)
    {
        var args = OmaSnapArguments.Capture(new HostedCaptureRequest(target), "/r/out.png", "/r/out.json");

        Assert.That(args, Is.EqualTo(new[] { "--host", "xerahs", "--output", "/r/out.png", "--result-json", "/r/out.json", "--no-recents", flag }));
    }

    [Test]
    public void Capture_PreselectedRegionAndEditor_NeverKeepsRecents()
    {
        var request = new HostedCaptureRequest(HostedCaptureTarget.Region)
        {
            Region = new System.Drawing.Rectangle(10, 20, 300, 200),
            Editor = "overlay"
        };

        var args = OmaSnapArguments.Capture(request, "/o.png", "/o.json");

        Assert.That(args.Skip(6), Is.EqualTo(new[] { "--no-recents", "--capture-region", "--region", "10,20,300,200", "--editor", "overlay" }));
    }

    [Test]
    public void Paths_WithSpacesAndDashes_StaySingleArguments()
    {
        var args = OmaSnapArguments.Capture(new HostedCaptureRequest(HostedCaptureTarget.Smart), "/tmp/a b/-x.png", "/tmp/a b/r.json");

        Assert.That(args, Does.Contain("/tmp/a b/-x.png"));
    }

    [Test]
    public void HostUploadCommand_QuotesOnlyWhenNeeded()
    {
        Assert.That(OmaSnapClient.FormatCommand(["/usr/lib/xerahs/omaxerahs", "upload"]), Is.EqualTo("/usr/lib/xerahs/omaxerahs upload"));
        Assert.That(OmaSnapClient.FormatCommand(["/opt/my apps/omaxerahs", "upload", "a\"b"]), Is.EqualTo("\"/opt/my apps/omaxerahs\" upload \"a\\\"b\""));
    }

    [Test]
    public void ResultParser_RejectsOutputOutsideTheRequestedPath()
    {
        string expected = Path.Combine(Path.GetTempPath(), "expected.png");
        string json = "{\"schemaVersion\":1,\"status\":\"ok\",\"path\":\"/etc/passwd\"}";

        HostedCaptureResult result = OmaSnapResultParser.Parse(json, 0, expected);

        Assert.That(result.Status, Is.EqualTo(HostedCaptureStatus.Failed));
        Assert.That(result.Error, Does.Contain("unexpected path"));
    }

    [Test]
    public void Annotate_AppendsOptionalMonitorAndQuickCopyFlags()
    {
        var baseArgs = OmaSnapArguments.Annotate("/in.png", "/out.png", "/res.json", "overlay");
        Assert.That(baseArgs, Does.Contain("--no-recents"));
        Assert.That(baseArgs, Does.Not.Contain("--handoff-monitor"));
        Assert.That(baseArgs, Does.Not.Contain("--host-click-copy"));
        Assert.That(baseArgs, Does.Not.Contain("--host-esc-discards"));

        var fullArgs = OmaSnapArguments.Annotate("/in.png", "/out.png", "/res.json", "overlay", "DP-2", clickToCopy: true, escDiscards: true);
        Assert.That(fullArgs, Is.EqualTo(new[]
        {
            "--host", "xerahs", "--file", "/in.png", "--output", "/out.png",
            "--result-json", "/res.json", "--editor", "overlay", "--no-recents",
            "--handoff-monitor", "DP-2", "--host-click-copy", "--host-esc-discards"
        }));
    }

    [Test]
    public void ResultParser_DistinguishesDiscardedFromCancelled_AndReadsAction()
    {
        string tempPng = Path.Combine(Path.GetTempPath(), $"xerahs-parse-{Guid.NewGuid():N}.png");
        File.WriteAllBytes(tempPng, [1, 2, 3]);
        try
        {
            HostedCaptureResult discarded = OmaSnapResultParser.Parse("{\"schemaVersion\":1,\"status\":\"discarded\"}", 3, tempPng);
            HostedCaptureResult cancelled = OmaSnapResultParser.Parse("{\"schemaVersion\":1,\"status\":\"cancelled\"}", 3, tempPng);
            HostedCaptureResult copyOnly = OmaSnapResultParser.Parse($"{{\"schemaVersion\":1,\"status\":\"ok\",\"path\":\"{tempPng.Replace("\\", "\\\\")}\",\"action\":\"copy\"}}", 0, tempPng);
            HostedCaptureResult legacyOk = OmaSnapResultParser.Parse($"{{\"schemaVersion\":1,\"status\":\"ok\",\"path\":\"{tempPng.Replace("\\", "\\\\")}\"}}", 0, tempPng);

            Assert.Multiple(() =>
            {
                Assert.That(discarded.Status, Is.EqualTo(HostedCaptureStatus.Cancelled));
                Assert.That(discarded.Discard, Is.True);
                Assert.That(cancelled.Status, Is.EqualTo(HostedCaptureStatus.Cancelled));
                Assert.That(cancelled.Discard, Is.False);
                Assert.That(copyOnly.IsOk, Is.True);
                Assert.That(copyOnly.Action, Is.EqualTo("copy"));
                Assert.That(legacyOk.IsOk, Is.True);
                Assert.That(legacyOk.Action, Is.Null);
            });
        }
        finally
        {
            File.Delete(tempPng);
        }
    }

    [Test]
    public void MonitorResolver_PrefersExplicitThenRegionThenCursor_AndSkipsFallback()
    {
        var top = new LinuxMonitorSnapshot("DP-1", "DP-1", "", "", "", new Rectangle(0, 0, 3840, 2160), new Rectangle(0, 0, 1920, 1080),
            new Rectangle(0, 0, 3840, 2160), new Rectangle(0, 0, 1920, 1080), 0, 0, 0, 0, 2.0, 60, 0, true, "hyprctl");
        var bottom = new LinuxMonitorSnapshot("HDMI-A-1", "HDMI-A-1", "", "", "", new Rectangle(0, 2160, 2560, 1440), new Rectangle(0, 1080, 2560, 1440),
            new Rectangle(0, 2160, 2560, 1440), new Rectangle(0, 1080, 2560, 1440), 0, 0, 0, 0, 1.0, 60, 0, false, "hyprctl");
        var fallback = new LinuxMonitorSnapshot("Virtual", "Virtual", "", "", "", new Rectangle(0, 0, 1920, 1080), new Rectangle(0, 0, 1920, 1080),
            new Rectangle(0, 0, 1920, 1080), new Rectangle(0, 0, 1920, 1080), 0, 0, 0, 0, 1.0, 60, 0, true, "fallback");

        bool cursorCalled = false;
        string? explicitWin = OmaSnapMonitorResolver.Resolve("eDP-1", new Rectangle(0, 1200, 100, 100), () => [top, bottom], () => { cursorCalled = true; return new Point(10, 10); });
        string? regionWin = OmaSnapMonitorResolver.Resolve(null, new Rectangle(100, 1070, 200, 200), () => [top, bottom], () => { cursorCalled = true; return new Point(10, 10); });
        string? cursorWin = OmaSnapMonitorResolver.Resolve(null, null, () => [top, bottom], () => new Point(500, 1200));
        string? ignoredFallback = OmaSnapMonitorResolver.Resolve(null, new Rectangle(10, 10, 50, 50), () => [fallback], () => new Point(10, 10));

        Assert.Multiple(() =>
        {
            Assert.That(explicitWin, Is.EqualTo("eDP-1"));
            Assert.That(regionWin, Is.EqualTo("HDMI-A-1"));
            Assert.That(cursorCalled, Is.False, "cursor lookup must not run when explicit monitor or region already matched");
            Assert.That(cursorWin, Is.EqualTo("HDMI-A-1"));
            Assert.That(ignoredFallback, Is.Null);
        });
    }

    [Test]
    public void WaylandCliCapture_TryParseSlurpGeometry_ParsesValidAndRejectsInvalid()
    {
        Assert.That(WaylandCliCapture.TryParseSlurpGeometry("120,80 300x200", out Rectangle parsed), Is.True);
        Assert.That(parsed, Is.EqualTo(new Rectangle(120, 80, 300, 200)));
        Assert.That(WaylandCliCapture.TryParseSlurpGeometry("-1920,1080 640x480\n", out Rectangle neg), Is.True);
        Assert.That(neg, Is.EqualTo(new Rectangle(-1920, 1080, 640, 480)));
        Assert.That(WaylandCliCapture.TryParseSlurpGeometry("120,80 0x200", out _), Is.False);
        Assert.That(WaylandCliCapture.TryParseSlurpGeometry("bad", out _), Is.False);
    }

    [TestCase(3, "{\"status\":\"ok\"}", HostedCaptureStatus.Cancelled)]
    [TestCase(2, "", HostedCaptureStatus.Failed)]
    [TestCase(1, "", HostedCaptureStatus.Failed)]
    public void ResultParser_ExitCodes(int exitCode, string json, HostedCaptureStatus expected)
    {
        Assert.That(OmaSnapResultParser.Parse(json, exitCode, "/tmp/x.png").Status, Is.EqualTo(expected));
    }

    [Test]
    [Platform("Linux")]
    public void Locator_PrefersOverrideThenEnvThenBundledThenPackagedThenPath()
    {
        var env = new Dictionary<string, string?>
        {
            [OmaSnapLocator.PathOverrideVariable] = "/env/omasnap",
            ["PATH"] = "/usr/local/bin:/home/u/.local/bin"
        };

        var candidates = OmaSnapLocator.GetCandidates(key => env.GetValueOrDefault(key), "/opt/xerahs", "/dev/omasnap");

        Assert.That(candidates, Is.EqualTo(new[]
        {
            "/dev/omasnap", "/env/omasnap", "/opt/xerahs/omasnap/omasnap", OmaSnapLocator.PackagedPath,
            "/usr/local/bin/omasnap", "/home/u/.local/bin/omasnap"
        }));
    }

    [Test]
    [Platform("Linux")]
    public void RuntimeFolder_UsesXdgRuntimeDirOrPrivateTmp()
    {
        Assert.That(OmaSnapRuntimeFolder.Resolve(k => k == "XDG_RUNTIME_DIR" ? "/run/user/1000" : null, () => "1000"),
            Is.EqualTo("/run/user/1000/xerahs/omasnap"));
        Assert.That(OmaSnapRuntimeFolder.Resolve(_ => null, () => "1000"),
            Is.EqualTo(Path.Combine(Path.GetTempPath(), "xerahs-1000", "omasnap")));
    }
}
