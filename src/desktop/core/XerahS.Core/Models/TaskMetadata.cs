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

using XerahS.Common;
using XerahS.Platform.Abstractions;
using SkiaSharp;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;

namespace XerahS.Core;

/// <summary>
/// Metadata about a capture task including window info and captured image
/// </summary>
public class TaskMetadata : IDisposable
{
    private const int WindowInfoMaxLength = 255;

    public SKBitmap? Image { get; set; }

    public string? UploadURL { get; set; }

    public string? OcrText { get; set; }

    /// <summary>Output name (for example "DP-1") where the capture was taken, when known.</summary>
    public string? CapturedMonitor { get; set; }

    /// <summary>Captured desktop region, when known, used to open follow-up editors on the same monitor.</summary>
    public Rectangle? CapturedRegion { get; set; }

    private string? windowTitle;

    public string? WindowTitle
    {
        get => windowTitle;
        set => windowTitle = value?.Truncate(WindowInfoMaxLength);
    }

    private string? processName;

    public string? ProcessName
    {
        get => processName;
        set => processName = value?.Truncate(WindowInfoMaxLength);
    }

    public TaskMetadata()
    {
    }

    public TaskMetadata(SKBitmap image)
    {
        Image = image;
    }

    public void UpdateInfo(WindowInfo? windowInfo)
    {
        if (windowInfo != null)
        {
            WindowTitle = windowInfo.Title;
            ProcessName = null;
            if (windowInfo.ProcessId is > 0 and <= int.MaxValue)
            {
                try
                {
                    using var process = Process.GetProcessById((int)windowInfo.ProcessId);
                    ProcessName = process.ProcessName;
                }
                catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception or NotSupportedException)
                {
                    // A window can outlive its process lookup; metadata must not prevent capture.
                }
            }
        }
    }

    public void Dispose()
    {
        Image?.Dispose();
    }
}
