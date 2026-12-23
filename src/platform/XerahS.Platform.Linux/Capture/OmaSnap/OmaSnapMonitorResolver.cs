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

using System.Drawing;
using XerahS.Platform.Linux.Services;

namespace XerahS.Platform.Linux.Capture.OmaSnap;

/// <summary>
/// Resolves the Wayland/Hyprland output name for OmaSnap's <c>--handoff-monitor</c> flag:
/// explicit monitor first, then the output with the largest overlap against the captured region
/// (preferring logical compositor coordinates), then the output under the cursor.
/// </summary>
internal static class OmaSnapMonitorResolver
{
    public static string? Resolve(
        string? explicitMonitor,
        Rectangle? captureRegion,
        Func<IReadOnlyList<LinuxMonitorSnapshot>> monitorProvider,
        Func<Point?> cursorPositionProvider)
    {
        if (!string.IsNullOrWhiteSpace(explicitMonitor))
        {
            return explicitMonitor.Trim();
        }

        IReadOnlyList<LinuxMonitorSnapshot> monitors = monitorProvider();
        if (monitors.Count == 0)
        {
            return null;
        }

        var usable = monitors
            .Where(m => !string.IsNullOrWhiteSpace(m.Name) &&
                        !string.Equals(m.Source, "fallback", StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (usable.Count == 0)
        {
            return null;
        }

        if (captureRegion is { Width: > 0, Height: > 0 } region)
        {
            string? byLogical = FindLargestOverlap(usable, region, m => m.LogicalBounds);
            if (byLogical != null)
            {
                return byLogical;
            }

            string? byPhysical = FindLargestOverlap(usable, region, m => m.PhysicalBounds);
            if (byPhysical != null)
            {
                return byPhysical;
            }
        }

        Point? cursor = cursorPositionProvider();
        if (cursor.HasValue)
        {
            LinuxMonitorSnapshot? byLogicalCursor = usable.FirstOrDefault(m => m.LogicalBounds.Contains(cursor.Value));
            if (byLogicalCursor != null)
            {
                return byLogicalCursor.Name;
            }

            LinuxMonitorSnapshot? byPhysicalCursor = usable.FirstOrDefault(m => m.PhysicalBounds.Contains(cursor.Value));
            if (byPhysicalCursor != null)
            {
                return byPhysicalCursor.Name;
            }
        }

        return null;
    }

    private static string? FindLargestOverlap(
        IReadOnlyList<LinuxMonitorSnapshot> monitors,
        Rectangle region,
        Func<LinuxMonitorSnapshot, Rectangle> boundsSelector)
    {
        string? bestName = null;
        long bestArea = 0;

        foreach (LinuxMonitorSnapshot monitor in monitors)
        {
            Rectangle overlap = Rectangle.Intersect(boundsSelector(monitor), region);
            if (overlap.Width <= 0 || overlap.Height <= 0)
            {
                continue;
            }

            long area = (long)overlap.Width * overlap.Height;
            if (area > bestArea)
            {
                bestArea = area;
                bestName = monitor.Name;
            }
        }

        return bestName;
    }
}
