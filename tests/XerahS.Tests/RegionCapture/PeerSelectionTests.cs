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
using Avalonia.Headless.NUnit;
using Avalonia.Media.Imaging;
using NUnit.Framework;
using SkiaSharp;
using XerahS.RegionCapture;
using XerahS.RegionCapture.Models;
using XerahS.RegionCapture.Services;
using XerahS.RegionCapture.UI;
using CapturePixelPoint = XerahS.RegionCapture.Models.PixelPoint;
using CapturePixelRect = XerahS.RegionCapture.Models.PixelRect;

namespace XerahS.Tests.RegionCapture;

[TestFixture]
[NonParallelizable]
public class PeerSelectionTests
{
    private static readonly CapturePixelRect RightMonitor = new(800, 0, 800, 600);

    [AvaloniaTest]
    public void PeerSelectionLightsOnlyItsPartOfThisMonitor()
    {
        var control = CreateControl();
        var window = Host(control);
        try
        {
            AssertBrightness(control, 100, 300, 128, "before peer selection");

            control.ShowPeerSelection(new CapturePixelRect(500, 100, 500, 400));

            AssertBrightness(control, 100, 300, 255, "inside peer selection");
            AssertBrightness(control, 400, 300, 128, "outside peer selection");

            control.ShowPeerSelection(CapturePixelRect.Empty);

            AssertBrightness(control, 100, 300, 128, "after peer selection cleared");
        }
        finally { window.Close(); }
    }

    [AvaloniaTest]
    public void PeerSelectionReplacesThisMonitorsSelectionWithoutEchoingIt()
    {
        var control = CreateControl();
        var state = GetStateMachine(control);
        var echoed = new List<CapturePixelRect>();
        var window = Host(control);
        try
        {
            state.BeginDrag(new CapturePixelPoint(1200, 100));
            state.UpdateCursorPosition(new CapturePixelPoint(1500, 500));
            state.EndDrag();
            Assert.That(state.CurrentState, Is.EqualTo(CaptureState.Selected));

            control.SelectionChanged += echoed.Add;
            control.ShowPeerSelection(new CapturePixelRect(500, 100, 500, 400));

            Assert.That(state.CurrentState, Is.EqualTo(CaptureState.Hovering));
            Assert.That(state.SelectionRect.IsEmpty, Is.True);
            Assert.That(echoed, Is.Empty);
            AssertBrightness(control, 100, 300, 255, "peer selection");
            AssertBrightness(control, 500, 300, 128, "old selection");
        }
        finally { window.Close(); }
    }

    private static RegionCaptureControl CreateControl() =>
        new(new MonitorInfo("Right", RightMonitor, RightMonitor, 1, false), new RegionCaptureOptions
        {
            UseTransparentOverlay = true,
            EnableWindowSnapping = false,
            EnableMagnifier = false,
            ShowScreenCrosshair = false,
            ShowInfo = false,
            QuickCrop = false,
            DimOpacity = 0.5
        });

    private static SelectionStateMachine GetStateMachine(RegionCaptureControl control) =>
        (SelectionStateMachine)typeof(RegionCaptureControl).GetField("_stateMachine", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(control)!;

    private static Window Host(RegionCaptureControl control)
    {
        var backdrop = new Border { Background = global::Avalonia.Media.Brushes.White, Child = control };
        var window = new Window { Width = 800, Height = 600, Content = backdrop };
        window.Show();
        control.UpdateLayout();
        return window;
    }

    private static void AssertBrightness(Control control, int x, int y, int expected, string phase)
    {
        control.InvalidateVisual();
        using var target = new RenderTargetBitmap(new PixelSize(800, 600), new Vector(96, 96));
        target.Render((Control)control.Parent!);
        using var stream = new MemoryStream();
        target.Save(stream, PngBitmapEncoderOptions.Default);
        stream.Position = 0;
        using var bitmap = SKBitmap.Decode(stream);
        Assert.That((int)bitmap.GetPixel(x, y).Red, Is.EqualTo(expected).Within(2), phase);
    }
}
