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

using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using NUnit.Framework;
using SkiaSharp;
using XerahS.RegionCapture;
using XerahS.RegionCapture.Services;
using XerahS.RegionCapture.UI;
using CaptureMonitorInfo = XerahS.RegionCapture.Models.MonitorInfo;
using CapturePixelPoint = XerahS.RegionCapture.Models.PixelPoint;
using CapturePixelRect = XerahS.RegionCapture.Models.PixelRect;

namespace XerahS.Tests.RegionCapture;

/// <summary>
/// Covers the monitor layout from issue #319: two 3840x2160 monitors of equal size, the primary at 175%
/// and a secondary to its left at 200%. Each overlay must show only its own part of the frozen screen.
/// </summary>
[TestFixture]
[NonParallelizable]
public class MixedDpiEqualSizeMonitorTests
{
    private const int BitmapWidth = 7680;
    private const int BitmapHeight = 2160;

    private static readonly CaptureMonitorInfo Primary = new(
        @"\\.\DISPLAY1",
        new CapturePixelRect(0, 0, 3840, 2160),
        new CapturePixelRect(0, 0, 3840, 2076),
        1.75,
        IsPrimary: true);

    private static readonly CaptureMonitorInfo Secondary = new(
        @"\\.\DISPLAY2",
        new CapturePixelRect(-3840, 0, 3840, 2160),
        new CapturePixelRect(-3840, 0, 3840, 2064),
        2.0,
        IsPrimary: false);

    private static CaptureMonitorInfo MonitorFor(bool primary) => primary ? Primary : Secondary;

    [TestCase(true)]
    [TestCase(false)]
    public void WindowsLayout_PlacesOverlayOnItsOwnMonitorAtFullPhysicalSize(bool primary)
    {
        CaptureMonitorInfo monitor = MonitorFor(primary);

        OverlayWindowLayout layout = OverlayWindowLayoutCalculator.Calculate(
            monitor,
            isWindows: true,
            isLinux: false,
            isAvaloniaWayland: false);

        Assert.Multiple(() =>
        {
            Assert.That(layout.Position, Is.EqualTo(monitor.PhysicalBounds.TopLeft));
            Assert.That(layout.Width * monitor.ScaleFactor, Is.EqualTo(3840).Within(0.001));
            Assert.That(layout.Height * monitor.ScaleFactor, Is.EqualTo(2160).Within(0.001));
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public void FrozenScreen_MapsEachMonitorToItsOwnHalf_InEitherEnumerationOrder(bool primaryFirst)
    {
        CapturePixelRect virtualBounds = CreateCoordinateService(primaryFirst).GetVirtualScreenBounds();

        SKRectI secondary = BackgroundBitmapMapper.MapRectToBitmapInt(
            Secondary.PhysicalBounds, virtualBounds, BitmapWidth, BitmapHeight);
        SKRectI primary = BackgroundBitmapMapper.MapRectToBitmapInt(
            Primary.PhysicalBounds, virtualBounds, BitmapWidth, BitmapHeight);

        Assert.Multiple(() =>
        {
            Assert.That(virtualBounds, Is.EqualTo(new CapturePixelRect(-3840, 0, BitmapWidth, BitmapHeight)));
            Assert.That(secondary, Is.EqualTo(new SKRectI(0, 0, 3840, 2160)));
            Assert.That(primary, Is.EqualTo(new SKRectI(3840, 0, 7680, 2160)));
        });
    }

    [Test]
    public void MonitorLookup_KeepsBothSidesOfTheSharedEdgeOnTheirOwnMonitor()
    {
        CoordinateTranslationService service = CreateCoordinateService(primaryFirst: true);

        Assert.Multiple(() =>
        {
            Assert.That(service.GetMonitorAt(new CapturePixelPoint(-1, 1000)), Is.EqualTo(Secondary));
            Assert.That(service.GetMonitorAt(new CapturePixelPoint(0, 1000)), Is.EqualTo(Primary));
        });
    }

    [AvaloniaTest]
    [TestCase(true)]
    [TestCase(false)]
    public void Overlay_DrawsOnlyItsOwnMonitorPixels(bool primary)
    {
        CaptureMonitorInfo monitor = MonitorFor(primary);

        // Red = secondary, blue = primary. A green "window" sits on the secondary only.
        using var frozenScreen = new SKBitmap(BitmapWidth, BitmapHeight, SKColorType.Bgra8888, SKAlphaType.Premul);
        using (var canvas = new SKCanvas(frozenScreen))
        {
            canvas.Clear(SKColors.Blue);
            using var red = new SKPaint { Color = SKColors.Red };
            using var green = new SKPaint { Color = SKColors.Lime };
            canvas.DrawRect(SKRect.Create(0, 0, 3840, 2160), red);
            canvas.DrawRect(SKRect.Create(1000, 600, 1600, 1000), green);
        }

        var control = new RegionCaptureControl(monitor, new RegionCaptureOptions
        {
            BackgroundImage = frozenScreen,
            DimOpacity = 0,
            EnableMagnifier = false,
            EnableWindowSnapping = false,
            ShowInfo = false,
            ShowScreenCrosshair = false
        });
        UseReporterMonitors(GetCoordinateService(control), primaryFirst: true);

        var window = new Window
        {
            WindowDecorations = WindowDecorations.None,
            Width = monitor.PhysicalBounds.Width / monitor.ScaleFactor,
            Height = monitor.PhysicalBounds.Height / monitor.ScaleFactor,
            Content = control
        };

        try
        {
            window.Show();
            using var frame = window.CaptureRenderedFrame();
            Assert.That(frame, Is.Not.Null);

            using SKBitmap overlay = Decode(frame!);
            SKColor Sample(int physicalX, int physicalY) => overlay.GetPixel(
                (int)(physicalX / monitor.ScaleFactor), (int)(physicalY / monitor.ScaleFactor));

            SKColor background = primary ? SKColors.Blue : SKColors.Red;
            SKColor windowArea = primary ? SKColors.Blue : SKColors.Lime;

            Assert.Multiple(() =>
            {
                AssertColor(Sample(200, 200), background, "top left");
                AssertColor(Sample(3600, 200), background, "top right");
                AssertColor(Sample(200, 2000), background, "bottom left");
                AssertColor(Sample(3600, 2000), background, "bottom right");
                AssertColor(Sample(1100, 700), windowArea, "window top left");
                AssertColor(Sample(2500, 1500), windowArea, "window bottom right");
            });
        }
        finally
        {
            window.Close();
        }
    }

    private static void AssertColor(SKColor actual, SKColor expected, string where)
    {
        Assert.That(actual.Red, Is.EqualTo(expected.Red).Within(8), $"{where} red");
        Assert.That(actual.Green, Is.EqualTo(expected.Green).Within(8), $"{where} green");
        Assert.That(actual.Blue, Is.EqualTo(expected.Blue).Within(8), $"{where} blue");
    }

    private static SKBitmap Decode(global::Avalonia.Media.Imaging.Bitmap frame)
    {
        using var stream = new MemoryStream();
        frame.Save(stream, global::Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        stream.Position = 0;
        return SKBitmap.Decode(stream);
    }

    private static CoordinateTranslationService CreateCoordinateService(bool primaryFirst)
    {
        var service = new CoordinateTranslationService();
        UseReporterMonitors(service, primaryFirst);
        return service;
    }

    private static CoordinateTranslationService GetCoordinateService(RegionCaptureControl control)
    {
        FieldInfo field = typeof(RegionCaptureControl).GetField(
            "_coordinateService", BindingFlags.Instance | BindingFlags.NonPublic)!;
        return (CoordinateTranslationService)field.GetValue(control)!;
    }

    private static void UseReporterMonitors(CoordinateTranslationService service, bool primaryFirst)
    {
        FieldInfo field = typeof(CoordinateTranslationService).GetField(
            "_monitors", BindingFlags.Instance | BindingFlags.NonPublic)!;
        CaptureMonitorInfo[] monitors = primaryFirst ? [Primary, Secondary] : [Secondary, Primary];
        field.SetValue(service, monitors);
    }
}
