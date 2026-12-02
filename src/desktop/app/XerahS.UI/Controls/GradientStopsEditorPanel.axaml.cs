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

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using ShareX.ImageEditor.Core.ImageEffects.Drawings;
using SkiaSharp;
using AvaloniaColor = Avalonia.Media.Color;

namespace XerahS.UI.Controls;

public partial class GradientStopsEditorPanel : UserControl
{
    private static readonly DrawingGradientType[] GradientDirections = Enum.GetValues<DrawingGradientType>();
    private readonly DrawBackgroundEffect _effect;
    private readonly Action? _onChanged;
    private readonly Dictionary<DrawingGradientStop, Control> _stopRows = new();
    private ComboBox _directionComboBox = null!;
    private StackPanel _stopsPanel = null!;

    public GradientStopsEditorPanel() : this(new DrawBackgroundEffect())
    {
    }

    public GradientStopsEditorPanel(DrawBackgroundEffect effect, Action? onChanged = null)
    {
        _effect = effect ?? throw new ArgumentNullException(nameof(effect));
        _effect.GradientStops ??= new List<DrawingGradientStop>();
        _onChanged = onChanged;

        AvaloniaXamlLoader.Load(this);
        _directionComboBox = this.FindControl<ComboBox>("DirectionComboBox")!;
        _stopsPanel = this.FindControl<StackPanel>("StopsPanel")!;

        _directionComboBox.ItemsSource = GradientDirections;
        _directionComboBox.SelectedIndex = Math.Max(0, Array.IndexOf(GradientDirections, _effect.GradientType));
        _directionComboBox.SelectionChanged += (_, _) =>
        {
            if (_directionComboBox.SelectedIndex >= 0 && _directionComboBox.SelectedIndex < GradientDirections.Length)
            {
                _effect.GradientType = GradientDirections[_directionComboBox.SelectedIndex];
                NotifyChanged();
            }
        };

        RebuildStops();
    }

    private void RebuildStops()
    {
        _stopsPanel.Children.Clear();
        _stopRows.Clear();

        DrawingGradientStop[] ordered = _effect.GradientStops.OrderBy(stop => stop.Location).ToArray();
        for (int i = 0; i < ordered.Length; i++)
        {
            DrawingGradientStop stop = ordered[i];
            var row = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
                ColumnSpacing = 8
            };

            var swatch = new Border
            {
                Width = 28,
                Height = 24,
                CornerRadius = new CornerRadius(3),
                BorderBrush = new SolidColorBrush(AvaloniaColor.FromRgb(112, 112, 112)),
                BorderThickness = new Thickness(1),
                Background = new SolidColorBrush(ToAvaloniaColor(stop.Color))
            };

            var colorButton = new Button
            {
                Content = swatch,
                Width = 42,
                Padding = new Thickness(4)
            };
            AutomationProperties.SetName(colorButton, $"Stop {i + 1} Color");

            var picker = new ColorView
            {
                MinWidth = 320,
                Color = ToAvaloniaColor(stop.Color),
                IsAlphaVisible = true,
                IsColorPreviewVisible = true
            };
            picker.PropertyChanged += (_, e) =>
            {
                if (e.Property == ColorView.ColorProperty)
                {
                    stop.Color = ToSkColor(picker.Color);
                    swatch.Background = new SolidColorBrush(picker.Color);
                    NotifyChanged();
                }
            };
            colorButton.Flyout = new Flyout { Content = picker };
            row.Children.Add(colorButton);

            var location = new NumericUpDown
            {
                Minimum = 0,
                Maximum = 100,
                Increment = 1,
                FormatString = "0'%'",
                Value = (decimal)stop.Location
            };
            AutomationProperties.SetName(location, $"Stop {i + 1} Location");
            location.ValueChanged += (_, _) =>
            {
                stop.Location = (float)(location.Value ?? 0m);
                ReorderStops();
                NotifyChanged();
            };
            Grid.SetColumn(location, 1);
            row.Children.Add(location);

            var removeButton = new Button { Content = "Remove" };
            AutomationProperties.SetName(removeButton, $"Remove Stop {i + 1}");
            removeButton.Click += (_, _) =>
            {
                _effect.GradientStops.Remove(stop);
                RebuildStops();
                NotifyChanged();
            };
            Grid.SetColumn(removeButton, 2);
            row.Children.Add(removeButton);

            _stopsPanel.Children.Add(row);
            _stopRows[stop] = row;
        }
    }

    private void ReorderStops()
    {
        DrawingGradientStop[] orderedStops = _effect.GradientStops.OrderBy(stop => stop.Location).ToArray();
        _effect.GradientStops.Clear();
        _effect.GradientStops.AddRange(orderedStops);

        for (int targetIndex = 0; targetIndex < orderedStops.Length; targetIndex++)
        {
            if (!_stopRows.TryGetValue(orderedStops[targetIndex], out Control? row))
            {
                continue;
            }

            int currentIndex = _stopsPanel.Children.IndexOf(row);
            if (currentIndex >= 0 && currentIndex != targetIndex)
            {
                _stopsPanel.Children.Move(currentIndex, targetIndex);
            }
        }
    }

    private void OnAddStopClick(object? sender, RoutedEventArgs e)
    {
        float nextLocation = _effect.GradientStops.Count == 0
            ? 0f
            : Math.Min(100f, _effect.GradientStops.Max(stop => stop.Location) + 10f);
        _effect.GradientStops.Add(new DrawingGradientStop(SKColors.White, nextLocation));
        RebuildStops();
        NotifyChanged();
    }

    private void NotifyChanged() => _onChanged?.Invoke();

    private static AvaloniaColor ToAvaloniaColor(SKColor color) =>
        AvaloniaColor.FromArgb(color.Alpha, color.Red, color.Green, color.Blue);

    private static SKColor ToSkColor(AvaloniaColor color) =>
        new(color.R, color.G, color.B, color.A);
}
