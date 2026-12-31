using NUnit.Framework;
using XerahS.RegionCapture.Models;
using XerahS.RegionCapture.Services;

namespace XerahS.Tests.Services;

[TestFixture]
public class WaylandMonitorLayoutNormalizerTests
{
    [Test]
    public void Normalize_HidpiPrimaryOnLeft_ComputesPhysicalBoundsSeparatelyFromOverlayBounds()
    {
        var screens = new[]
        {
            new AvaloniaScreenLayout(
                DeviceName: "Primary",
                Bounds: new PixelRect(0, 0, 1920, 1080),
                WorkingArea: new PixelRect(0, 24, 1920, 1056),
                ScaleFactor: 2.0,
                IsPrimary: true),
            new AvaloniaScreenLayout(
                DeviceName: "Secondary",
                Bounds: new PixelRect(1920, 0, 1920, 1080),
                WorkingArea: new PixelRect(1920, 0, 1920, 1040),
                ScaleFactor: 1.0,
                IsPrimary: false)
        };

        var monitors = WaylandMonitorLayoutNormalizer.Normalize(screens);

        Assert.That(monitors, Has.Count.EqualTo(2));

        Assert.Multiple(() =>
        {
            Assert.That(monitors[0].PhysicalBounds, Is.EqualTo(new PixelRect(0, 0, 3840, 2160)));
            Assert.That(monitors[0].OverlayBounds, Is.EqualTo(new PixelRect(0, 0, 1920, 1080)));
            Assert.That(monitors[0].WorkArea, Is.EqualTo(new PixelRect(0, 48, 3840, 2112)));

            Assert.That(monitors[1].PhysicalBounds, Is.EqualTo(new PixelRect(3840, 0, 1920, 1080)));
            Assert.That(monitors[1].OverlayBounds, Is.EqualTo(new PixelRect(1920, 0, 1920, 1080)));
            Assert.That(monitors[1].WorkArea, Is.EqualTo(new PixelRect(3840, 0, 1920, 1040)));
        });
    }

    [Test]
    public void Normalize_LeftOfPrimary_ShiftsCaptureSpaceToLeftmostPhysicalOrigin()
    {
        var screens = new[]
        {
            new AvaloniaScreenLayout(
                DeviceName: "Left",
                Bounds: new PixelRect(-1920, 0, 1920, 1080),
                WorkingArea: new PixelRect(-1920, 0, 1920, 1040),
                ScaleFactor: 1.0,
                IsPrimary: false),
            new AvaloniaScreenLayout(
                DeviceName: "Primary",
                Bounds: new PixelRect(0, 0, 1920, 1080),
                WorkingArea: new PixelRect(0, 0, 1920, 1080),
                ScaleFactor: 2.0,
                IsPrimary: true)
        };

        var monitors = WaylandMonitorLayoutNormalizer.Normalize(screens);

        Assert.That(monitors, Has.Count.EqualTo(2));

        Assert.Multiple(() =>
        {
            Assert.That(monitors[0].PhysicalBounds, Is.EqualTo(new PixelRect(0, 0, 1920, 1080)));
            Assert.That(monitors[0].OverlayBounds, Is.EqualTo(new PixelRect(-1920, 0, 1920, 1080)));

            Assert.That(monitors[1].PhysicalBounds, Is.EqualTo(new PixelRect(1920, 0, 3840, 2160)));
            Assert.That(monitors[1].OverlayBounds, Is.EqualTo(new PixelRect(0, 0, 1920, 1080)));
        });
    }

    [Test]
    public void Normalize_VerticalMixedDpi_StacksPhysicalYByCumulativeRowHeight()
    {
        var screens = new[]
        {
            new AvaloniaScreenLayout(
                DeviceName: "TopHiDpi",
                Bounds: new PixelRect(0, 0, 1920, 1080),
                WorkingArea: new PixelRect(0, 0, 1920, 1040),
                ScaleFactor: 2.0,
                IsPrimary: true),
            new AvaloniaScreenLayout(
                DeviceName: "BottomLoDpi",
                Bounds: new PixelRect(0, 1080, 1920, 1080),
                WorkingArea: new PixelRect(0, 1080, 1920, 1040),
                ScaleFactor: 1.0,
                IsPrimary: false)
        };

        var monitors = WaylandMonitorLayoutNormalizer.Normalize(screens);

        Assert.That(monitors, Has.Count.EqualTo(2));

        Assert.Multiple(() =>
        {
            Assert.That(monitors[0].PhysicalBounds, Is.EqualTo(new PixelRect(0, 0, 3840, 2160)));
            Assert.That(monitors[1].PhysicalBounds, Is.EqualTo(new PixelRect(0, 2160, 1920, 1080)));
        });
    }

    [Test]
    public void Normalize_TwoByTwoMixedDpiGrid_UsesCumulativeOriginsOnBothAxes()
    {
        var screens = new[]
        {
            new AvaloniaScreenLayout("TopLeft", new PixelRect(0, 0, 1920, 1080), new PixelRect(0, 0, 1920, 1040), 2.0, true),
            new AvaloniaScreenLayout("TopRight", new PixelRect(1920, 0, 1920, 1080), new PixelRect(1920, 0, 1920, 1040), 1.0, false),
            new AvaloniaScreenLayout("BottomLeft", new PixelRect(0, 1080, 1920, 1080), new PixelRect(0, 1080, 1920, 1040), 1.0, false),
            new AvaloniaScreenLayout("BottomRight", new PixelRect(1920, 1080, 1920, 1080), new PixelRect(1920, 1080, 1920, 1040), 2.0, false)
        };

        var monitors = WaylandMonitorLayoutNormalizer.Normalize(screens);

        Assert.That(monitors, Has.Count.EqualTo(4));

        var byName = monitors.ToDictionary(m => m.DeviceName);

        Assert.Multiple(() =>
        {
            Assert.That(byName["TopLeft"].PhysicalBounds, Is.EqualTo(new PixelRect(0, 0, 3840, 2160)));
            Assert.That(byName["TopRight"].PhysicalBounds, Is.EqualTo(new PixelRect(3840, 0, 1920, 1080)));
            Assert.That(byName["BottomLeft"].PhysicalBounds, Is.EqualTo(new PixelRect(0, 2160, 1920, 1080)));
            Assert.That(byName["BottomRight"].PhysicalBounds, Is.EqualTo(new PixelRect(3840, 2160, 3840, 2160)));
        });
    }

    [Test]
    public void Normalize_EqualScaleStaggeredMonitors_KeepsCompositorOffsets()
    {
        // Layout from issue #339. The physical size is the size of the captured desktop image.
        var monitors = NormalizeByName(
            Screen("DP-2", new PixelRect(1920, 308, 2560, 1440), 1.0, isPrimary: true),
            Screen("DP-1", new PixelRect(0, 568, 1920, 1080), 1.0),
            Screen("HDMI-A-1", new PixelRect(4480, 0, 1080, 1920), 1.0));

        Assert.Multiple(() =>
        {
            Assert.That(monitors["DP-2"].PhysicalBounds, Is.EqualTo(new PixelRect(1920, 308, 2560, 1440)));
            Assert.That(monitors["DP-1"].PhysicalBounds, Is.EqualTo(new PixelRect(0, 568, 1920, 1080)));
            Assert.That(monitors["HDMI-A-1"].PhysicalBounds, Is.EqualTo(new PixelRect(4480, 0, 1080, 1920)));
            Assert.That(monitors.Values.Max(m => m.PhysicalBounds.Right), Is.EqualTo(5560));
            Assert.That(monitors.Values.Max(m => m.PhysicalBounds.Bottom), Is.EqualTo(1920));
        });
    }

    [Test]
    public void Normalize_EqualScaleStackedMonitorsWithDifferentX_KeepsHorizontalOffset()
    {
        // The top monitor starts left of and above the origin, and has a 40 px panel at the top.
        var monitors = NormalizeByName(
            new AvaloniaScreenLayout("Top", new PixelRect(-320, -1440, 2560, 1440), new PixelRect(-320, -1400, 2560, 1400), 1.0, false),
            Screen("Bottom", new PixelRect(0, 0, 1920, 1080), 1.0, isPrimary: true));

        Assert.Multiple(() =>
        {
            Assert.That(monitors["Top"].PhysicalBounds, Is.EqualTo(new PixelRect(0, 0, 2560, 1440)));
            Assert.That(monitors["Top"].WorkArea, Is.EqualTo(new PixelRect(0, 40, 2560, 1400)));
            Assert.That(monitors["Top"].OverlayBounds, Is.EqualTo(new PixelRect(-320, -1440, 2560, 1440)));
            Assert.That(monitors["Bottom"].PhysicalBounds, Is.EqualTo(new PixelRect(320, 1440, 1920, 1080)));
        });
    }

    [Test]
    public void Normalize_EqualFractionalScale_LeavesNoGapBetweenAdjacentMonitors()
    {
        // 1366x768 at 1.25 has no whole logical size (1092.8 x 614.4), so rounding matters here.
        var monitors = NormalizeByName(
            Screen("Left", new PixelRect(0, 0, 1093, 614), 1.25, isPrimary: true),
            Screen("Right", new PixelRect(1093, 200, 1536, 864), 1.25),
            Screen("Below", new PixelRect(0, 614, 1093, 614), 1.25));

        Assert.Multiple(() =>
        {
            Assert.That(monitors["Left"].PhysicalBounds, Is.EqualTo(new PixelRect(0, 0, 1366, 768)));
            Assert.That(monitors["Right"].PhysicalBounds, Is.EqualTo(new PixelRect(1366, 250, 1920, 1080)));
            Assert.That(monitors["Below"].PhysicalBounds, Is.EqualTo(new PixelRect(0, 768, 1366, 768)));
        });
    }

    private static AvaloniaScreenLayout Screen(string name, PixelRect bounds, double scale, bool isPrimary = false) =>
        new(name, bounds, bounds, scale, isPrimary);

    private static Dictionary<string, MonitorInfo> NormalizeByName(params AvaloniaScreenLayout[] screens) =>
        WaylandMonitorLayoutNormalizer.Normalize(screens).ToDictionary(m => m.DeviceName);
}
