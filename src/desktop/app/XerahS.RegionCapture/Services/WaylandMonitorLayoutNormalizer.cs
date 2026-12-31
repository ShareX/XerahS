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
using XerahS.RegionCapture.Models;

namespace XerahS.RegionCapture.Services;

internal readonly record struct AvaloniaScreenLayout(
    string DeviceName,
    PixelRect Bounds,
    PixelRect WorkingArea,
    double ScaleFactor,
    bool IsPrimary);

internal static class WaylandMonitorLayoutNormalizer
{
    private const double ScaleTolerance = 0.0001;

    private static bool UseLegacyNormalizer =>
        string.Equals(Environment.GetEnvironmentVariable("XERAHS_LEGACY_MONITOR_NORMALIZER"), "1", StringComparison.Ordinal);

    public static IReadOnlyList<MonitorInfo> Normalize(IReadOnlyList<AvaloniaScreenLayout> screens)
    {
        if (screens.Count == 0)
        {
            return [];
        }

        return UseLegacyNormalizer
            ? LegacyNormalize(screens)
            : NormalizeLayout(screens);
    }

    /// <summary>
    /// With one shared scale, the compositor's layout maps directly to pixels, so offsets between
    /// monitors are kept. With mixed scales there is no single logical-to-pixel factor, so each
    /// distinct X is a column and each distinct Y a row, and their pixel extents are added up.
    /// Known limit: that grid is wrong for mixed-scale monitors that are also staggered.
    /// LinuxScreenService in XerahS.Platform.Linux must follow the same rule.
    /// </summary>
    private static IReadOnlyList<MonitorInfo> NormalizeLayout(IReadOnlyList<AvaloniaScreenLayout> screens)
    {
        var normalizedScreens = screens
            .Select(screen => new NormalizedScreen(screen, GetSafeScaleFactor(screen.ScaleFactor)))
            .ToArray();

        double scale = normalizedScreens[0].ScaleFactor;
        if (normalizedScreens.All(screen => Math.Abs(screen.ScaleFactor - scale) < ScaleTolerance))
        {
            double minLogicalX = normalizedScreens.Min(screen => screen.Layout.Bounds.X);
            double minLogicalY = normalizedScreens.Min(screen => screen.Layout.Bounds.Y);

            return BuildMonitors(
                normalizedScreens,
                screen => ScaleToPhysical(screen.Layout.Bounds.X - minLogicalX, scale),
                screen => ScaleToPhysical(screen.Layout.Bounds.Y - minLogicalY, scale));
        }

        var physicalXByLogicalColumn = BuildCumulativeOrigins(
            normalizedScreens,
            screen => screen.Layout.Bounds.X,
            screen => screen.PhysicalWidth);

        var physicalYByLogicalRow = BuildCumulativeOrigins(
            normalizedScreens,
            screen => screen.Layout.Bounds.Y,
            screen => screen.PhysicalHeight);

        return BuildMonitors(
            normalizedScreens,
            screen => physicalXByLogicalColumn[screen.Layout.Bounds.X],
            screen => physicalYByLogicalRow[screen.Layout.Bounds.Y]);
    }

    private static IReadOnlyList<MonitorInfo> LegacyNormalize(IReadOnlyList<AvaloniaScreenLayout> screens)
    {
        var normalizedScreens = screens
            .Select(screen => new NormalizedScreen(screen, GetSafeScaleFactor(screen.ScaleFactor)))
            .ToArray();

        var physicalXByLogicalColumn = BuildCumulativeOrigins(
            normalizedScreens,
            screen => screen.Layout.Bounds.X,
            screen => screen.PhysicalWidth);

        double minLogicalY = normalizedScreens.Min(screen => screen.Layout.Bounds.Y);

        var physicalYByScreen = normalizedScreens.ToDictionary(
            screen => screen,
            screen => ScaleToPhysical(screen.Layout.Bounds.Y - minLogicalY, screen.ScaleFactor));

        return BuildMonitors(
            normalizedScreens,
            screen => physicalXByLogicalColumn[screen.Layout.Bounds.X],
            screen => physicalYByScreen[screen]);
    }

    private static Dictionary<double, double> BuildCumulativeOrigins<T>(
        IReadOnlyList<T> items,
        Func<T, double> logicalCoordinateSelector,
        Func<T, double> physicalExtentSelector)
    {
        var groups = items
            .GroupBy(logicalCoordinateSelector)
            .OrderBy(group => group.Key)
            .ToArray();

        var origins = new Dictionary<double, double>(groups.Length);
        double currentPhysicalOrigin = 0;

        foreach (var group in groups)
        {
            origins[group.Key] = currentPhysicalOrigin;
            currentPhysicalOrigin += group.Max(physicalExtentSelector);
        }

        return origins;
    }

    private static IReadOnlyList<MonitorInfo> BuildMonitors(
        IReadOnlyList<NormalizedScreen> normalizedScreens,
        Func<NormalizedScreen, double> physicalXSelector,
        Func<NormalizedScreen, double> physicalYSelector)
    {
        var monitors = new List<MonitorInfo>(normalizedScreens.Count);
        foreach (var screen in normalizedScreens)
        {
            double physicalX = physicalXSelector(screen);
            double physicalY = physicalYSelector(screen);

            var physicalBounds = new PixelRect(
                physicalX,
                physicalY,
                screen.PhysicalWidth,
                screen.PhysicalHeight);

            var overlayBounds = screen.Layout.Bounds;
            var overlayWorkArea = screen.Layout.WorkingArea;
            var physicalWorkArea = new PixelRect(
                physicalBounds.X + ScaleToPhysical(overlayWorkArea.X - overlayBounds.X, screen.ScaleFactor),
                physicalBounds.Y + ScaleToPhysical(overlayWorkArea.Y - overlayBounds.Y, screen.ScaleFactor),
                ScaleToPhysical(overlayWorkArea.Width, screen.ScaleFactor),
                ScaleToPhysical(overlayWorkArea.Height, screen.ScaleFactor));

            monitors.Add(new MonitorInfo(
                DeviceName: screen.Layout.DeviceName,
                PhysicalBounds: physicalBounds,
                WorkArea: physicalWorkArea,
                ScaleFactor: screen.ScaleFactor,
                IsPrimary: screen.Layout.IsPrimary,
                OverlayBoundsOverride: overlayBounds,
                OverlayWorkAreaOverride: overlayWorkArea));
        }

        return monitors;
    }

    private static double GetSafeScaleFactor(double scaleFactor)
    {
        return scaleFactor > 0 ? scaleFactor : 1.0;
    }

    private static double ScaleToPhysical(double logicalValue, double scaleFactor)
    {
        return Math.Round(logicalValue * scaleFactor);
    }

    private readonly record struct NormalizedScreen(AvaloniaScreenLayout Layout, double ScaleFactor)
    {
        public double PhysicalWidth => ScaleToPhysical(Layout.Bounds.Width, ScaleFactor);
        public double PhysicalHeight => ScaleToPhysical(Layout.Bounds.Height, ScaleFactor);
    }
}
