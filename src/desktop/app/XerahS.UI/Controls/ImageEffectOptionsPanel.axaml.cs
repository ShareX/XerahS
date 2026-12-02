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
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using ShareX.ImageEditor.Core.ImageEffects;
using ShareX.ImageEditor.Core.ImageEffects.Drawings;
using ShareX.ImageEditor.Core.ImageEffects.Manipulations;
using SkiaSharp;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Reflection;
using System.Text;
using AvaloniaColor = Avalonia.Media.Color;
using DrawingColor = System.Drawing.Color;

namespace XerahS.UI.Controls;

public partial class ImageEffectOptionsPanel : UserControl
{
    public static readonly StyledProperty<ImageEffect?> SelectedEffectProperty =
        AvaloniaProperty.Register<ImageEffectOptionsPanel, ImageEffect?>(nameof(SelectedEffect));

    private StackPanel _editorPanel = null!;
    private TextBlock _effectTitle = null!;
    private bool _isBuilding;

    public ImageEffect? SelectedEffect
    {
        get => GetValue(SelectedEffectProperty);
        set => SetValue(SelectedEffectProperty, value);
    }

    public event EventHandler? EffectPropertyChanged;

    public ImageEffectOptionsPanel()
    {
        AvaloniaXamlLoader.Load(this);
        _editorPanel = this.FindControl<StackPanel>("EditorPanel")!;
        _effectTitle = this.FindControl<TextBlock>("EffectTitle")!;
        ShowEmptyState();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SelectedEffectProperty)
        {
            RebuildEditors();
        }
    }

    private void RebuildEditors()
    {
        _editorPanel.Children.Clear();
        ImageEffect? effect = SelectedEffect;

        if (effect == null)
        {
            ShowEmptyState();
            return;
        }

        _effectTitle.Text = $"{effect.Name} options";
        _isBuilding = true;
        try
        {
            if (effect is ResizeCanvasImageEffect canvasEffect)
            {
                BuildResizeCanvasEditors(canvasEffect);
            }
            else if (effect is DrawBackgroundEffect backgroundEffect)
            {
                BuildDrawBackgroundEditors(backgroundEffect);
            }
            else
            {
                BuildReflectionEditors(effect);
            }
        }
        finally
        {
            _isBuilding = false;
        }
    }

    private void ShowEmptyState()
    {
        _effectTitle.Text = "Effect options";
        _editorPanel.Children.Clear();
        _editorPanel.Children.Add(new TextBlock
        {
            Text = "Select an effect to edit its properties.",
            Foreground = Brushes.Gray,
            TextWrapping = TextWrapping.Wrap
        });
    }

    private void BuildResizeCanvasEditors(ResizeCanvasImageEffect effect)
    {
        var marginGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,*,*,*"),
            ColumnSpacing = 6
        };

        (string Label, int Initial, Action<int> Setter)[] sides =
        [
            ("L", effect.Left, v => effect.Left = v),
            ("T", effect.Top, v => effect.Top = v),
            ("R", effect.Right, v => effect.Right = v),
            ("B", effect.Bottom, v => effect.Bottom = v)
        ];

        for (int i = 0; i < sides.Length; i++)
        {
            var side = sides[i];
            var stack = new StackPanel { Spacing = 2 };
            stack.Children.Add(new TextBlock
            {
                Text = side.Label,
                HorizontalAlignment = HorizontalAlignment.Center,
                FontSize = 11
            });

            var input = new NumericUpDown
            {
                Minimum = -10000,
                Maximum = 10000,
                Increment = 1,
                ShowButtonSpinner = false,
                FormatString = "0",
                HorizontalContentAlignment = HorizontalAlignment.Center,
                Value = side.Initial
            };
            AutomationProperties.SetName(input, $"Canvas {side.Label}");
            input.ValueChanged += (_, _) =>
            {
                if (_isBuilding) return;
                side.Setter((int)(input.Value ?? 0m));
                NotifyChanged();
            };

            stack.Children.Add(input);
            Grid.SetColumn(stack, i);
            marginGrid.Children.Add(stack);
        }

        AddOptionRow("Margin", marginGrid, "Canvas padding on left, top, right, and bottom edges in pixels.");

        Control colorButton = CreateColorButton(
            ToAvaloniaColor(effect.BackgroundColor),
            color =>
            {
                effect.BackgroundColor = ToSkColor(color);
                NotifyChanged();
            },
            "Background color");
        AddOptionRow("Background color", colorButton, "Fill color for the expanded canvas edges.");
    }

    private void BuildDrawBackgroundEditors(DrawBackgroundEffect effect)
    {
        effect.GradientStops ??= new List<DrawingGradientStop>();

        Control colorButton = CreateColorButton(
            ToAvaloniaColor(effect.Color),
            color =>
            {
                effect.Color = ToSkColor(color);
                NotifyChanged();
            },
            "Color");
        AddOptionRow("Color", colorButton, "Solid background fill color.");

        var useGradientToggle = new ToggleSwitch
        {
            IsChecked = effect.UseGradient,
            OnContent = string.Empty,
            OffContent = string.Empty,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        AutomationProperties.SetName(useGradientToggle, "Use gradient");
        useGradientToggle.PropertyChanged += (_, e) =>
        {
            if (_isBuilding) return;
            if (e.Property == ToggleButton.IsCheckedProperty)
            {
                effect.UseGradient = useGradientToggle.IsChecked == true;
                NotifyChanged();
            }
        };
        AddOptionRow("Use gradient", useGradientToggle, "Fill background with gradient color stops instead of solid color.");

        var editGradientButton = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Left
        };
        AutomationProperties.SetName(editGradientButton, "Edit gradient");

        void UpdateGradientButtonText()
        {
            int count = effect.GradientStops.Count;
            editGradientButton.Content = count == 1
                ? "Edit gradient (1 stop)"
                : $"Edit gradient ({count} stops)";
        }

        UpdateGradientButtonText();
        var flyoutPanel = new GradientStopsEditorPanel(effect, () =>
        {
            UpdateGradientButtonText();
            NotifyChanged();
        });
        var flyout = new Flyout { Content = flyoutPanel };
        flyout.Closed += (_, _) => UpdateGradientButtonText();
        editGradientButton.Flyout = flyout;

        AddOptionRow("Gradient", editGradientButton, "Configure gradient direction and color stops.");
    }

    private void BuildReflectionEditors(ImageEffect effect)
    {
        PropertyInfo[] properties = effect.GetType()
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.CanRead && p.CanWrite)
            .Where(p => p.GetCustomAttribute<BrowsableAttribute>()?.Browsable != false)
            .ToArray();

        if (properties.Length == 0)
        {
            _editorPanel.Children.Add(new TextBlock
            {
                Text = "This effect has no configurable options.",
                Foreground = Brushes.Gray,
                TextWrapping = TextWrapping.Wrap
            });
            return;
        }

        foreach (PropertyInfo property in properties)
        {
            Control editor = CreateReflectionEditor(effect, property);
            string displayName = GetDisplayName(property);
            string description = property.GetCustomAttribute<DescriptionAttribute>()?.Description ?? string.Empty;
            AddOptionRow(displayName, editor, description);
        }
    }

    private Control CreateReflectionEditor(ImageEffect effect, PropertyInfo property)
    {
        Type type = property.PropertyType;
        object? value = property.GetValue(effect);
        string displayName = GetDisplayName(property);

        if (type == typeof(bool))
        {
            var toggle = new ToggleSwitch
            {
                IsChecked = value as bool? ?? false,
                OnContent = string.Empty,
                OffContent = string.Empty,
                HorizontalAlignment = HorizontalAlignment.Left
            };
            AutomationProperties.SetName(toggle, displayName);
            toggle.PropertyChanged += (_, e) =>
            {
                if (_isBuilding) return;
                if (e.Property == ToggleButton.IsCheckedProperty)
                {
                    property.SetValue(effect, toggle.IsChecked == true);
                    NotifyChanged();
                }
            };
            return toggle;
        }

        if (type.IsEnum)
        {
            object[] values = Enum.GetValues(type).Cast<object>().ToArray();
            var combo = new ComboBox
            {
                ItemsSource = values,
                SelectedItem = value,
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            AutomationProperties.SetName(combo, displayName);
            combo.SelectionChanged += (_, _) =>
            {
                if (_isBuilding || combo.SelectedItem == null) return;
                property.SetValue(effect, combo.SelectedItem);
                NotifyChanged();
            };
            return combo;
        }

        if (IsNumericType(type))
        {
            bool isFloating = type == typeof(float) || type == typeof(double) || type == typeof(decimal);
            var (min, max) = GetNumericBounds(property);
            var number = new NumericUpDown
            {
                Minimum = min,
                Maximum = max,
                Increment = isFloating ? 0.1m : 1m,
                FormatString = isFloating ? "0.###" : "0",
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Value = value != null ? Convert.ToDecimal(value, CultureInfo.InvariantCulture) : 0m
            };
            AutomationProperties.SetName(number, displayName);
            number.ValueChanged += (_, _) =>
            {
                if (_isBuilding) return;
                decimal raw = number.Value ?? 0m;
                object converted = Convert.ChangeType(raw, type, CultureInfo.InvariantCulture);
                property.SetValue(effect, converted);
                NotifyChanged();
            };
            return number;
        }

        if (type == typeof(SKColor))
        {
            SKColor initial = value is SKColor c ? c : SKColors.Transparent;
            return CreateColorButton(
                ToAvaloniaColor(initial),
                color =>
                {
                    property.SetValue(effect, ToSkColor(color));
                    NotifyChanged();
                },
                displayName);
        }

        if (type == typeof(DrawingColor))
        {
            DrawingColor initial = value is DrawingColor c ? c : DrawingColor.Transparent;
            return CreateColorButton(
                AvaloniaColor.FromArgb(initial.A, initial.R, initial.G, initial.B),
                color =>
                {
                    property.SetValue(effect, DrawingColor.FromArgb(color.A, color.R, color.G, color.B));
                    NotifyChanged();
                },
                displayName);
        }

        if (type == typeof(string))
        {
            var textBox = new TextBox
            {
                Text = value as string ?? string.Empty
            };
            AutomationProperties.SetName(textBox, displayName);
            textBox.TextChanged += (_, _) =>
            {
                if (_isBuilding) return;
                property.SetValue(effect, textBox.Text ?? string.Empty);
                NotifyChanged();
            };
            return textBox;
        }

        return new TextBlock
        {
            Text = $"({type.Name})",
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = Brushes.Gray
        };
    }

    private void AddOptionRow(string labelText, Control editor, string? tooltip)
    {
        var row = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("125, *"),
            ColumnSpacing = 10,
            MinHeight = 32
        };

        var label = new TextBlock
        {
            Text = labelText,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12
        };

        if (!string.IsNullOrWhiteSpace(tooltip))
        {
            ToolTip.SetTip(label, tooltip);
        }

        row.Children.Add(label);
        Grid.SetColumn(editor, 1);
        row.Children.Add(editor);
        _editorPanel.Children.Add(row);
    }

    private Button CreateColorButton(AvaloniaColor initialColor, Action<AvaloniaColor> onColorChanged, string accessibleName)
    {
        var swatch = new Border
        {
            Width = 28,
            Height = 20,
            CornerRadius = new CornerRadius(3),
            BorderBrush = new SolidColorBrush(AvaloniaColor.FromRgb(112, 112, 112)),
            BorderThickness = new Thickness(1)
        };
        var hexText = new TextBlock
        {
            VerticalAlignment = VerticalAlignment.Center,
            FontWeight = FontWeight.Normal
        };
        var content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8
        };
        content.Children.Add(swatch);
        content.Children.Add(hexText);

        void UpdatePreview(AvaloniaColor color)
        {
            swatch.Background = new SolidColorBrush(color);
            hexText.Text = color.A == byte.MaxValue
                ? $"#{color.R:X2}{color.G:X2}{color.B:X2}"
                : $"#{color.A:X2}{color.R:X2}{color.G:X2}{color.B:X2}";
        }

        UpdatePreview(initialColor);

        var button = new Button
        {
            Content = content,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        AutomationProperties.SetName(button, accessibleName);

        var picker = new ColorView
        {
            MinWidth = 320,
            Color = initialColor,
            IsAlphaVisible = true,
            IsColorPreviewVisible = true
        };
        picker.PropertyChanged += (_, e) =>
        {
            if (_isBuilding) return;
            if (e.Property == ColorView.ColorProperty)
            {
                UpdatePreview(picker.Color);
                onColorChanged(picker.Color);
            }
        };
        button.Flyout = new Flyout { Content = picker };
        return button;
    }

    private void NotifyChanged() => EffectPropertyChanged?.Invoke(this, EventArgs.Empty);

    private static bool IsNumericType(Type type) =>
        type == typeof(int) || type == typeof(long) || type == typeof(short) ||
        type == typeof(float) || type == typeof(double) || type == typeof(decimal);

    private static (decimal Minimum, decimal Maximum) GetNumericBounds(PropertyInfo property)
    {
        var range = property.GetCustomAttribute<RangeAttribute>();
        if (range != null &&
            decimal.TryParse(range.Minimum?.ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out decimal min) &&
            decimal.TryParse(range.Maximum?.ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out decimal max))
        {
            return (min, max);
        }

        return (-1_000_000m, 1_000_000m);
    }

    private static string GetDisplayName(PropertyInfo property)
    {
        var displayName = property.GetCustomAttribute<DisplayNameAttribute>();
        if (!string.IsNullOrWhiteSpace(displayName?.DisplayName))
        {
            return displayName.DisplayName;
        }

        string name = property.Name;
        if (string.IsNullOrEmpty(name))
        {
            return name;
        }

        var builder = new StringBuilder(name.Length + 4);
        builder.Append(name[0]);
        for (int i = 1; i < name.Length; i++)
        {
            char current = name[i];
            if (char.IsUpper(current) && !char.IsUpper(name[i - 1]))
            {
                builder.Append(' ');
                builder.Append(char.ToLowerInvariant(current));
            }
            else
            {
                builder.Append(current);
            }
        }

        return builder.ToString();
    }

    private static AvaloniaColor ToAvaloniaColor(SKColor color) =>
        AvaloniaColor.FromArgb(color.Alpha, color.Red, color.Green, color.Blue);

    private static SKColor ToSkColor(AvaloniaColor color) =>
        new(color.R, color.G, color.B, color.A);
}
