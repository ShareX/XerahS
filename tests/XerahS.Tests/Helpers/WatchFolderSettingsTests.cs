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
using Newtonsoft.Json;
using ShareX.ImageEditor.Core.ImageEffects.Drawings;
using SkiaSharp;
using XerahS.Core;
using XerahS.Core.Managers;

namespace XerahS.Tests.Helpers;

[TestFixture]
public class WatchFolderSettingsTests
{
    [Test]
    public void WatchFolderSettings_DefaultConvertMovToMp4BeforeProcessing_IsFalse()
    {
        var settings = new WatchFolderSettings();
        Assert.That(settings.ConvertMovToMp4BeforeProcessing, Is.False);
    }

    [Test]
    public void CloneTaskSettings_PreservesConvertMovToMp4BeforeProcessing()
    {
        var source = new TaskSettings
        {
            WatchFolderEnabled = true,
            WatchFolderList =
            {
                new WatchFolderSettings
                {
                    FolderPath = "C:\\watch",
                    Filter = "*.mov",
                    ConvertMovToMp4BeforeProcessing = true,
                    Enabled = true
                }
            }
        };

        TaskSettings clone = WatchFolderManager.CloneTaskSettings(source);

        Assert.That(clone.WatchFolderList.Count, Is.EqualTo(1));
        Assert.That(clone.WatchFolderList[0].ConvertMovToMp4BeforeProcessing, Is.True);
    }

    [Test]
    public void CloneTaskSettings_PreservesCustomTimeZoneId()
    {
        TimeZoneInfo customTimeZone = TimeZoneInfo.GetSystemTimeZones()
            .FirstOrDefault(x => x.Id != TimeZoneInfo.Utc.Id) ?? TimeZoneInfo.Utc;

        var source = new TaskSettings
        {
            UploadSettings =
            {
                UseCustomTimeZone = true,
                CustomTimeZone = customTimeZone
            }
        };

        TaskSettings clone = WatchFolderManager.CloneTaskSettings(source);

        Assert.That(clone.UploadSettings.UseCustomTimeZone, Is.True);
        Assert.That(clone.UploadSettings.CustomTimeZone.Id, Is.EqualTo(customTimeZone.Id));
    }

    [Test]
    public void CloneTaskSettings_PreservesImageEffectColors()
    {
        var color = new SKColor(12, 34, 56, 78);
        var source = new TaskSettings();
        source.ImageSettings.ImageEffectsPreset.Effects.Clear();
        source.ImageSettings.ImageEffectsPreset.Effects.Add(new DrawBackgroundEffect { Color = color });

        TaskSettings clone = WatchFolderManager.CloneTaskSettings(source);

        var effect = clone.ImageSettings.ImageEffectsPreset.Effects.Single() as DrawBackgroundEffect;
        Assert.That(effect, Is.Not.Null);
        Assert.That(effect!.Color, Is.EqualTo(color));
    }

    [Test]
    public void TaskSettings_DeserializesLegacyCustomTimeZoneObject()
    {
        const string json = """
                            {
                              "UploadSettings": {
                                "UseCustomTimeZone": true,
                                "CustomTimeZone": {
                                  "Id": "UTC"
                                }
                              }
                            }
                            """;

        TaskSettings? settings = JsonConvert.DeserializeObject<TaskSettings>(json);

        Assert.That(settings, Is.Not.Null);
        Assert.That(settings!.UploadSettings.UseCustomTimeZone, Is.True);
        Assert.That(settings.UploadSettings.CustomTimeZone.Id, Is.EqualTo(TimeZoneInfo.Utc.Id));
    }
}
