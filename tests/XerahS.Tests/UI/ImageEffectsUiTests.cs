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
using Avalonia.Controls.Primitives;
using Avalonia.Headless.NUnit;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using NUnit.Framework;
using ShareX.ImageEditor.Core.Editor;
using ShareX.ImageEditor.Core.ImageEffects.Drawings;
using ShareX.ImageEditor.Core.ImageEffects.Filters;
using ShareX.ImageEditor.Core.ImageEffects.Manipulations;
using SkiaSharp;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using XerahS.Core;
using XerahS.UI.Controls;
using XerahS.UI.Services;
using XerahS.UI.ViewModels;
using XerahS.UI.Views.Dialogs;

namespace XerahS.Tests.UI;

[TestFixture]
public class ImageEffectsUiTests
{
    [Test]
    public void FormatEffectSummary_ProducesExpectedDescriptions()
    {
        var canvas = new ResizeCanvasImageEffect { Left = 5, Top = 0, Right = 5, Bottom = 0 };
        var solidBackground = new DrawBackgroundEffect { Color = new SKColor(239, 185, 79, 255), UseGradient = false };
        var gradientBackground = new DrawBackgroundEffect
        {
            UseGradient = true,
            GradientType = DrawingGradientType.Horizontal,
            GradientStops =
            [
                new DrawingGradientStop(new SKColor(218, 180, 0, 0), 0f),
                new DrawingGradientStop(new SKColor(246, 203, 0, 255), 50f),
                new DrawingGradientStop(new SKColor(218, 180, 0, 0), 100f)
            ]
        };
        var shadow = new ShadowImageEffect { Size = 20 };
        var autoCrop = new AutoCropImageEffect();
        var tolerantCrop = new AutoCropImageEffect(SKColors.Transparent, 12);

        Assert.Multiple(() =>
        {
            Assert.That(ImageEffectsViewModel.FormatEffectSummary(canvas), Is.EqualTo("Resize canvas: 5, 0, 5, 0"));
            Assert.That(ImageEffectsViewModel.FormatEffectSummary(solidBackground), Is.EqualTo("Background: 239, 185, 79"));
            Assert.That(ImageEffectsViewModel.FormatEffectSummary(gradientBackground), Is.EqualTo("Background: Horizontal (3 stops)"));
            Assert.That(ImageEffectsViewModel.FormatEffectSummary(shadow), Is.EqualTo("Shadow: 20"));
            Assert.That(ImageEffectsViewModel.FormatEffectSummary(autoCrop), Is.EqualTo("Auto crop"));
            Assert.That(ImageEffectsViewModel.FormatEffectSummary(tolerantCrop), Is.EqualTo("Auto crop: 12"));
        });
    }

    [AvaloniaTest]
    public void DuplicateEffectCommand_DeepClonesGradientStopsAndSelectsClone()
    {
        using var editorCore = new EditorCore();
        var settings = new TaskSettingsImage();
        var original = new DrawBackgroundEffect
        {
            Color = new SKColor(0, 0, 0, 255),
            UseGradient = true,
            GradientType = DrawingGradientType.Horizontal,
            GradientStops =
            [
                new DrawingGradientStop(new SKColor(218, 180, 0, 0), 0f),
                new DrawingGradientStop(new SKColor(246, 203, 0, 255), 50f)
            ]
        };
        var trailing = new AutoCropImageEffect();
        settings.ImageEffectsPreset.Effects = [original, trailing];

        var viewModel = new ImageEffectsViewModel(settings, editorCore, new StubViewDialogService());
        viewModel.SelectedEffect = original;

        viewModel.DuplicateEffectCommand.Execute(null);

        Assert.That(viewModel.Effects, Has.Count.EqualTo(3));
        Assert.That(viewModel.EffectItems, Has.Count.EqualTo(3));
        Assert.That(viewModel.SelectedEffect, Is.SameAs(viewModel.Effects[1]));
        Assert.That(viewModel.SelectedEffectItem?.Effect, Is.SameAs(viewModel.Effects[1]));

        var cloned = viewModel.Effects[1] as DrawBackgroundEffect;
        Assert.That(cloned, Is.Not.Null);
        Assert.That(cloned, Is.Not.SameAs(original));
        Assert.That(cloned!.UseGradient, Is.True);
        Assert.That(cloned.GradientType, Is.EqualTo(DrawingGradientType.Horizontal));
        Assert.That(cloned.GradientStops, Has.Count.EqualTo(2));

        // Mutating the clone's gradient stops must not affect the original.
        cloned.GradientStops[0].Location = 25f;
        cloned.GradientStops.Add(new DrawingGradientStop(SKColors.White, 100f));
        Assert.That(original.GradientStops, Has.Count.EqualTo(2));
        Assert.That(original.GradientStops[0].Location, Is.EqualTo(0f));
    }

    [AvaloniaTest]
    public void MoveAndClearCommands_KeepEffectsEffectItemsAndSelectionInSync()
    {
        using var editorCore = new EditorCore();
        var first = new ResizeCanvasImageEffect { Left = 5, Right = 5 };
        var second = new DrawBackgroundEffect();
        var third = new AutoCropImageEffect();
        var settings = new TaskSettingsImage();
        settings.ImageEffectsPreset.Effects = [first, second, third];

        var viewModel = new ImageEffectsViewModel(settings, editorCore, new StubViewDialogService());
        viewModel.SelectedEffect = second;

        Assert.Multiple(() =>
        {
            Assert.That(viewModel.MoveEffectUpCommand.CanExecute(null), Is.True);
            Assert.That(viewModel.MoveEffectDownCommand.CanExecute(null), Is.True);
        });

        viewModel.MoveEffectUpCommand.Execute(null);
        Assert.Multiple(() =>
        {
            Assert.That(viewModel.Effects[0], Is.SameAs(second));
            Assert.That(viewModel.EffectItems[0].Effect, Is.SameAs(second));
            Assert.That(viewModel.SelectedEffect, Is.SameAs(second));
            Assert.That(viewModel.SelectedEffectItem?.Effect, Is.SameAs(second));
            Assert.That(viewModel.MoveEffectUpCommand.CanExecute(null), Is.False);
            Assert.That(viewModel.MoveEffectDownCommand.CanExecute(null), Is.True);
        });

        viewModel.MoveEffectDownCommand.Execute(null);
        Assert.Multiple(() =>
        {
            Assert.That(viewModel.Effects[1], Is.SameAs(second));
            Assert.That(viewModel.EffectItems[1].Effect, Is.SameAs(second));
            Assert.That(viewModel.SelectedEffect, Is.SameAs(second));
        });

        viewModel.ClearEffectsCommand.Execute(null);
        Assert.Multiple(() =>
        {
            Assert.That(viewModel.Effects, Is.Empty);
            Assert.That(viewModel.EffectItems, Is.Empty);
            Assert.That(viewModel.SelectedEffect, Is.Null);
            Assert.That(viewModel.SelectedEffectItem, Is.Null);
            Assert.That(viewModel.HasEffects, Is.False);
        });
    }

    [AvaloniaTest]
    public void ImageEffectOptionsPanel_RendersDedicatedCanvasAndBackgroundEditors()
    {
        var panel = new ImageEffectOptionsPanel();
        var window = new Window { Content = panel, Width = 420, Height = 500 };
        window.Show();

        try
        {
            var canvas = new ResizeCanvasImageEffect { Left = 5, Top = 2, Right = 5, Bottom = 2 };
            panel.SelectedEffect = canvas;
            panel.UpdateLayout();

            var numericInputs = panel.GetVisualDescendants().OfType<NumericUpDown>().ToList();
            Assert.That(numericInputs, Has.Count.EqualTo(4));
            Assert.That(numericInputs.Select(n => n.Value), Is.EquivalentTo(new decimal?[] { 5m, 2m, 5m, 2m }));

            var bg = new DrawBackgroundEffect
            {
                Color = new SKColor(239, 185, 79, 255),
                UseGradient = true,
                GradientStops =
                [
                    new DrawingGradientStop(new SKColor(218, 180, 0, 0), 0f),
                    new DrawingGradientStop(new SKColor(246, 203, 0, 255), 50f)
                ]
            };
            panel.SelectedEffect = bg;
            panel.UpdateLayout();

            var texts = panel.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
            Assert.That(texts, Does.Not.Contain("(List`1)"));

            var toggles = panel.GetVisualDescendants().OfType<ToggleSwitch>().ToList();
            Assert.That(toggles, Has.Count.EqualTo(1));
            Assert.That(toggles[0].IsChecked, Is.True);

            var gradientButton = panel.GetVisualDescendants()
                .OfType<Button>()
                .FirstOrDefault(b => b.Content is string s && s.Contains("Edit gradient", System.StringComparison.Ordinal));
            Assert.That(gradientButton, Is.Not.Null);
            Assert.That(gradientButton!.Content, Is.EqualTo("Edit gradient (2 stops)"));
            Assert.That(gradientButton.Flyout, Is.Not.Null);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTest]
    public void GradientStopsEditorPanel_EditsDirectionAndStopsAndNotifiesCaller()
    {
        var bg = new DrawBackgroundEffect
        {
            UseGradient = true,
            GradientType = DrawingGradientType.Vertical,
            GradientStops =
            [
                new DrawingGradientStop(new SKColor(218, 180, 0, 0), 0f),
                new DrawingGradientStop(new SKColor(246, 203, 0, 255), 50f)
            ]
        };
        int changeCount = 0;
        var editor = new GradientStopsEditorPanel(bg, () => changeCount++);
        var window = new Window { Content = editor, Width = 420, Height = 420 };
        window.Show();

        try
        {
            var stopsPanel = editor.FindControl<StackPanel>("StopsPanel")!;
            var directionCombo = editor.FindControl<ComboBox>("DirectionComboBox")!;
            var addStopButton = editor.FindControl<Button>("AddStopButton")!;

            Assert.That(stopsPanel.Children, Has.Count.EqualTo(2));

            directionCombo.SelectedIndex = 1; // Horizontal
            Assert.That(bg.GradientType, Is.EqualTo(DrawingGradientType.Horizontal));
            Assert.That(changeCount, Is.GreaterThanOrEqualTo(1));

            int beforeAdd = changeCount;
            addStopButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.That(bg.GradientStops, Has.Count.EqualTo(3));
            Assert.That(stopsPanel.Children, Has.Count.EqualTo(3));
            Assert.That(changeCount, Is.GreaterThan(beforeAdd));

            var firstRemoveButton = stopsPanel.GetVisualDescendants()
                .OfType<Button>()
                .First(b => Equals(b.Content, "Remove"));
            int beforeRemove = changeCount;
            firstRemoveButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.That(bg.GradientStops, Has.Count.EqualTo(2));
            Assert.That(stopsPanel.Children, Has.Count.EqualTo(2));
            Assert.That(changeCount, Is.GreaterThan(beforeRemove));
        }
        finally
        {
            window.Close();
        }
    }

    private sealed class StubViewDialogService : IViewDialogService
    {
        public Task ShowDialogAsync<TWindow>(object dataContext) where TWindow : class, new() => Task.CompletedTask;
        public Task<TResult?> ShowDialogAsync<TWindow, TResult>(object dataContext) where TWindow : class, new() => Task.FromResult(default(TResult));
        public Task<bool> ShowPluginInstallerAsync(PluginInstallerViewModel viewModel) => Task.FromResult(false);
        public Task<bool> ShowCustomUploaderEditorAsync(CustomUploaderEditorViewModel viewModel) => Task.FromResult(false);
        public Task<bool> ShowWorkflowEditorAsync(WorkflowEditorViewModel viewModel) => Task.FromResult(false);
        public Task ShowImageEffectsBrowserAsync(ImageEffectsViewModel viewModel) => Task.CompletedTask;
        public Task ShowFFmpegOptionsAsync(FFmpegOptionsViewModel viewModel) => Task.CompletedTask;
        public Task ShowMediaBrowserAsync(MediaBrowserViewModel viewModel) => Task.CompletedTask;
        public Task ShowQrCodeGeneratorAsync(QrCodeGeneratorViewModel viewModel) => Task.CompletedTask;
        public Task ShowShareLogsAsync(ShareLogsViewModel viewModel) => Task.CompletedTask;
        public Task<bool> ShowWatchFolderEditorAsync(WatchFolderEditViewModel viewModel) => Task.FromResult(false);
        public Task<OpenImageChoice> ShowOpenImageChoiceAsync() => Task.FromResult(OpenImageChoice.Cancel);
        public Task<string?> ShowFilePickerAsync(string title, IEnumerable<string>? filters = null) => Task.FromResult<string?>(null);
        public Task<string?> ShowSaveFilePickerAsync(string title, string suggestedFileName, string defaultExtension, IEnumerable<string>? filters = null) => Task.FromResult<string?>(null);
        public Task<string?> ShowSecretInputAsync(string title, string label) => Task.FromResult<string?>(null);
        public Task<string?> ShowFolderPickerAsync(string title) => Task.FromResult<string?>(null);
        public object? GetMainWindow() => null;
        public IEnumerable<object> GetOpenWindows() => [];
    }
}
