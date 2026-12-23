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

using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.VisualTree;
using NUnit.Framework;

namespace XerahS.Tests.UI;

[TestFixture]
public class ToolbarSeparatorTests
{
    // The Fluent template draws the line with an inner border that takes the separator's Height,
    // so a MinHeight on the separator alone leaves a single dot on screen.
    [AvaloniaTest]
    public void ToolbarSeparatorDrawsAVerticalLine()
    {
        var separator = new Separator { Classes = { "ToolbarSeparator" } };
        var window = new Window { Content = new StackPanel { Children = { separator } }, Width = 200, Height = 100 };
        window.Styles.Add(new StyleInclude(new Uri("avares://XerahS.UI/"))
        { Source = new Uri("avares://XerahS.UI/Themes/ThemeResources.axaml") });
        try
        {
            window.Show();
            Border line = separator.GetVisualDescendants().OfType<Border>().Single();
            Assert.Multiple(() =>
            {
                Assert.That(line.Bounds.Width, Is.EqualTo(1));
                Assert.That(line.Bounds.Height, Is.EqualTo(24));
            });
        }
        finally
        {
            window.Close();
        }
    }
}
