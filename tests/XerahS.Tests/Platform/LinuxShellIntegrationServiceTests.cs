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

using NUnit.Framework;
using XerahS.Common;
using XerahS.Platform.Linux.Services;

namespace XerahS.Tests.Platform;

public class LinuxShellIntegrationServiceTests
{
    [Test]
    [Platform("Linux")]
    public void SetPluginExtensionRegistration_WritesDesktopEntryWithoutByteOrderMark()
    {
        string desktopFile = Path.Combine(LinuxXdgDirectories.Detect().DataHome, "applications", "xerahs-xsdp.desktop");
        var service = new LinuxShellIntegrationService();

        try
        {
            service.SetPluginExtensionRegistration(true);

            byte[] content = File.ReadAllBytes(desktopFile);
            Assert.That(content.Take(15), Is.EqualTo("[Desktop Entry]"u8.ToArray()));
        }
        finally
        {
            service.SetPluginExtensionRegistration(false);
        }
    }

    [Test]
    [Platform("Linux")]
    public void SetPluginExtensionRegistration_WritesUnquotedFileFieldCode()
    {
        string desktopFile = Path.Combine(LinuxXdgDirectories.Detect().DataHome, "applications", "xerahs-xsdp.desktop");
        var service = new LinuxShellIntegrationService();

        try
        {
            service.SetPluginExtensionRegistration(true);

            Assert.That(File.ReadAllLines(desktopFile), Does.Contain($"Exec=\"{Environment.ProcessPath}\" %f"));
        }
        finally
        {
            service.SetPluginExtensionRegistration(false);
        }
    }
}
