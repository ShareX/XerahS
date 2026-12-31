using System.Drawing;
using NUnit.Framework;
using XerahS.Platform.Linux.Services;

namespace XerahS.Tests.Platform.Linux;

[TestFixture]
public class LinuxScreenServiceTests
{
    [Test]
    public void RunXrandrCapture_HappyPath_ExitsZeroAndReturnsStdout()
    {
        if (!OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS())
        {
            Assert.Ignore("POSIX-specific test (Linux/macOS).");
        }

        // Echo a small payload to stdout and exit 0. Verifies the happy
        // path through the run helper used by ParseScreens.
        var startUtc = DateTime.UtcNow;
        var (output, exitCode) = LinuxScreenService.TestAccessor
            .RunXrandrCapture("/bin/sh", "-c \"echo hello-screen; exit 0\"", 5000);
        var elapsedMs = (DateTime.UtcNow - startUtc).TotalMilliseconds;

        Assert.That(exitCode, Is.EqualTo(0),
            "Helper should report exit code 0 for a trivial echo+exit-0 command.");
        Assert.That(output, Does.Contain("hello-screen"),
            "Helper should capture stdout text from the child process.");
        Assert.That(elapsedMs, Is.LessThan(2000),
            "Helper took longer than 2s for a trivial exit-0 command.");
    }

    [Test]
    public void RunXrandrCapture_StderrExceedsPipeBuffer_ToolDoesNotBlock()
    {
        if (!OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS())
        {
            Assert.Ignore("POSIX-specific test (Linux/macOS).");
        }

        // The OS pipe buffer on POSIX systems is typically 64KB. We write
        // ~200KB of garbage to stderr and then exit 0. Without the async
        // stderr drainer the helper would deadlock (the child blocks
        // writing to a full pipe) and the call would only return after
        // the timeout, returning a null exit code. With the fix, the
        // exit code should be 0 and the call should complete well under
        // the timeout.
        const int payloadBytes = 200_000;
        const int timeoutMs = 5000;

        var startUtc = DateTime.UtcNow;
        var (output, exitCode) = LinuxScreenService.TestAccessor
            .RunXrandrCapture(
                "/bin/sh",
                $"-c \"yes x 2>&1 | head -c {payloadBytes} >/dev/null; echo done; exit 0\"",
                timeoutMs);
        var elapsedMs = (DateTime.UtcNow - startUtc).TotalMilliseconds;

        Assert.That(exitCode, Is.EqualTo(0),
            $"Tool wrote {payloadBytes} bytes to stderr and exited 0; helper should report exit code 0 " +
            $"but reported null (likely a pipe-fill deadlock). Elapsed: {elapsedMs:F0}ms.");
        Assert.That(output, Does.Contain("done"),
            "Helper should still capture stdout even when stderr is flooded.");
        Assert.That(elapsedMs, Is.LessThan(timeoutMs - 500),
            $"Helper took {elapsedMs:F0}ms which is too close to the {timeoutMs}ms timeout — " +
            "suggests the pipe-fill deadlock is not fully fixed.");
    }

    [Test]
    public void RunXrandrCapture_TimeoutReturnsNullExitCode()
    {
        if (!OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS())
        {
            Assert.Ignore("POSIX-specific test (Linux/macOS).");
        }

        // Sleep for 5s with a 1s timeout. The helper should kill the
        // child and return null exit code (and bound elapsed time).
        const int timeoutMs = 1000;
        const int sleepSeconds = 5;

        var startUtc = DateTime.UtcNow;
        var (output, exitCode) = LinuxScreenService.TestAccessor
            .RunXrandrCapture(
                "/bin/sh",
                $"-c \"sleep {sleepSeconds}; exit 0\"",
                timeoutMs);
        var elapsedMs = (DateTime.UtcNow - startUtc).TotalMilliseconds;

        Assert.That(exitCode, Is.Null,
            $"Helper should report null exit code on timeout but reported {exitCode}. Elapsed: {elapsedMs:F0}ms.");
        Assert.That(elapsedMs, Is.LessThan(3000),
            $"Helper took {elapsedMs:F0}ms on a {timeoutMs}ms timeout — should have killed the child earlier.");
    }

    [Test]
    public void RunXrandrCapture_NonZeroExit_ReturnsExitCode()
    {
        if (!OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS())
        {
            Assert.Ignore("POSIX-specific test (Linux/macOS).");
        }

        // Echo to stderr and exit 7. Verifies the helper surfaces the
        // non-zero exit code rather than swallowing it.
        var (output, exitCode) = LinuxScreenService.TestAccessor
            .RunXrandrCapture("/bin/sh", "-c \"echo noise 1>&2; exit 7\"", 5000);

        Assert.That(exitCode, Is.EqualTo(7),
            "Helper should report exit code 7 for a child that writes to stderr and exits 7.");
        // stdout is empty in this scenario
        Assert.That(output, Is.Empty.Or.Not.Contain("noise"),
            "Helper should not pull stderr text into the stdout field.");
    }

    [Test]
    public void ParseKScreenDoctorJson_EqualScaleStaggeredMonitors_KeepsCompositorOffsets()
    {
        // Layout from issue #339, where the captured desktop image is 5560x1920.
        const string json = """
        {
          "outputs": [
            { "name": "DP-2", "enabled": true, "connected": true, "scale": 1, "rotation": 1, "priority": 1,
              "pos": { "x": 1920, "y": 308 }, "size": { "width": 2560, "height": 1440 } },
            { "name": "DP-1", "enabled": true, "connected": true, "scale": 1, "rotation": 1, "priority": 3,
              "pos": { "x": 0, "y": 568 }, "size": { "width": 1920, "height": 1080 } },
            { "name": "HDMI-A-1", "enabled": true, "connected": true, "scale": 1, "rotation": 8, "priority": 2,
              "pos": { "x": 4480, "y": 0 }, "size": { "width": 1080, "height": 1920 } }
          ]
        }
        """;

        var monitors = LinuxScreenService.ParseKScreenDoctorJson(json).ToDictionary(m => m.Name);

        Assert.Multiple(() =>
        {
            Assert.That(monitors["DP-2"].PhysicalBounds, Is.EqualTo(new Rectangle(1920, 308, 2560, 1440)));
            Assert.That(monitors["DP-1"].PhysicalBounds, Is.EqualTo(new Rectangle(0, 568, 1920, 1080)));
            Assert.That(monitors["HDMI-A-1"].PhysicalBounds, Is.EqualTo(new Rectangle(4480, 0, 1080, 1920)));
            Assert.That(monitors.Values.Max(m => m.PhysicalBounds.Right), Is.EqualTo(5560));
            Assert.That(monitors.Values.Max(m => m.PhysicalBounds.Bottom), Is.EqualTo(1920));
        });
    }

    [Test]
    public void ParseHyprlandMonitorsJson_EqualScaleStackedMonitorsWithDifferentX_KeepsHorizontalOffset()
    {
        // The top monitor starts left of and above the origin, and has a 40 px bar at the top.
        const string json = """
        [
          { "id": 0, "name": "Top", "width": 2560, "height": 1440, "x": -320, "y": -1440, "scale": 1.0, "reserved": [0, 40, 0, 0] },
          { "id": 1, "name": "Bottom", "width": 1920, "height": 1080, "x": 0, "y": 0, "scale": 1.0 }
        ]
        """;

        var monitors = LinuxScreenService.ParseHyprlandMonitorsJson(json).ToDictionary(m => m.Name);

        Assert.Multiple(() =>
        {
            Assert.That(monitors["Top"].PhysicalBounds, Is.EqualTo(new Rectangle(0, 0, 2560, 1440)));
            Assert.That(monitors["Top"].WorkingAreaPhysical, Is.EqualTo(new Rectangle(0, 40, 2560, 1400)));
            Assert.That(monitors["Top"].LogicalBounds, Is.EqualTo(new Rectangle(-320, -1440, 2560, 1440)));
            Assert.That(monitors["Bottom"].PhysicalBounds, Is.EqualTo(new Rectangle(320, 1440, 1920, 1080)));
        });
    }

    [Test]
    public void ParseHyprlandMonitorsJson_EqualFractionalScale_LeavesNoGapBetweenAdjacentMonitors()
    {
        // 1366x768 at 1.25 has no whole logical size (1092.8 x 614.4), so rounding matters here.
        const string json = """
        [
          { "id": 0, "name": "Left", "width": 1366, "height": 768, "x": 0, "y": 0, "scale": 1.25 },
          { "id": 1, "name": "Right", "width": 1920, "height": 1080, "x": 1093, "y": 200, "scale": 1.25 },
          { "id": 2, "name": "Below", "width": 1366, "height": 768, "x": 0, "y": 614, "scale": 1.25 }
        ]
        """;

        var monitors = LinuxScreenService.ParseHyprlandMonitorsJson(json).ToDictionary(m => m.Name);

        Assert.Multiple(() =>
        {
            Assert.That(monitors["Left"].PhysicalBounds, Is.EqualTo(new Rectangle(0, 0, 1366, 768)));
            Assert.That(monitors["Right"].PhysicalBounds, Is.EqualTo(new Rectangle(1366, 250, 1920, 1080)));
            Assert.That(monitors["Below"].PhysicalBounds, Is.EqualTo(new Rectangle(0, 768, 1366, 768)));
        });
    }

    [Test]
    public void ParseHyprlandMonitorsJson_MixedScaleGrid_StillAddsUpColumnsAndRows()
    {
        const string json = """
        [
          { "id": 0, "name": "TopLeft", "width": 3840, "height": 2160, "x": 0, "y": 0, "scale": 2.0 },
          { "id": 1, "name": "TopRight", "width": 1920, "height": 1080, "x": 1920, "y": 0, "scale": 1.0 },
          { "id": 2, "name": "BottomLeft", "width": 1920, "height": 1080, "x": 0, "y": 1080, "scale": 1.0 },
          { "id": 3, "name": "BottomRight", "width": 3840, "height": 2160, "x": 1920, "y": 1080, "scale": 2.0 }
        ]
        """;

        var monitors = LinuxScreenService.ParseHyprlandMonitorsJson(json).ToDictionary(m => m.Name);

        Assert.Multiple(() =>
        {
            Assert.That(monitors["TopLeft"].PhysicalBounds, Is.EqualTo(new Rectangle(0, 0, 3840, 2160)));
            Assert.That(monitors["TopRight"].PhysicalBounds, Is.EqualTo(new Rectangle(3840, 0, 1920, 1080)));
            Assert.That(monitors["BottomLeft"].PhysicalBounds, Is.EqualTo(new Rectangle(0, 2160, 1920, 1080)));
            Assert.That(monitors["BottomRight"].PhysicalBounds, Is.EqualTo(new Rectangle(3840, 2160, 3840, 2160)));
        });
    }
}
