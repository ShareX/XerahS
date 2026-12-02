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
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.Input;
using ShareX.ImageEditor.Core.Editor;
using ShareX.ImageEditor.Core.ImageEffects;
using ShareX.ImageEditor.Core.ImageEffects.Drawings;
using ShareX.ImageEditor.Core.ImageEffects.Filters;
using ShareX.ImageEditor.Core.ImageEffects.Helpers;
using ShareX.ImageEditor.Core.ImageEffects.Manipulations;
using ShareX.ImageEditor.Presentation.Controls;
using SkiaSharp;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Linq;
using System.Reflection;
using EditorImageHelpers = ShareX.ImageEditor.Core.ImageEffects.Helpers.ImageHelpers;
using XerahS.Common;
using XerahS.Common.Helpers;
using XerahS.Core;
using XerahS.Core.Helpers;
using XerahS.UI.Services;

namespace XerahS.UI.ViewModels
{
    public partial class ImageEffectsViewModel : ViewModelBase
    {
        private TaskSettingsImage settings;
        private EditorCore editorCore;
        private SKBitmap? sourcePreviewBitmap;
        private const int PreviewWidth = 320;
        private const int PreviewHeight = 220;
        private bool isSyncSuspended;
        private bool _isSyncingEffectItems;
        private readonly IViewDialogService _dialogService;

        private bool canUndo;
        public bool CanUndo
        {
            get => canUndo;
            private set => SetProperty(ref canUndo, value);
        }

        private bool canRedo;
        public bool CanRedo
        {
            get => canRedo;
            private set => SetProperty(ref canRedo, value);
        }

        private string name = "New preset";
        public string Name
        {
            get => name;
            set
            {
                if (SetProperty(ref name, value))
                {
                    SyncToSettings();
                }
            }
        }

        public ObservableCollection<ImageEffect> Effects { get; private set; } = new ObservableCollection<ImageEffect>();

        public ObservableCollection<ImageEffectListItem> EffectItems { get; } = new ObservableCollection<ImageEffectListItem>();

        private ImageEffect? selectedEffect;
        public ImageEffect? SelectedEffect
        {
            get => selectedEffect;
            set
            {
                if (SetProperty(ref selectedEffect, value))
                {
                    SyncSelectedEffectItemFromSelectedEffect();
                    OnPropertyChanged(nameof(HasSelectedEffect));
                    UpdateEffectActionStates();
                }
            }
        }

        private ImageEffectListItem? selectedEffectItem;
        public ImageEffectListItem? SelectedEffectItem
        {
            get => selectedEffectItem;
            set
            {
                if (SetProperty(ref selectedEffectItem, value))
                {
                    SelectedEffect = value?.Effect;
                }
            }
        }

        public bool HasSelectedEffect => SelectedEffect != null;

        public bool HasEffects => Effects.Count > 0;

        public List<EffectCategory> AvailableEffects { get; private set; } = new();

        private Bitmap? previewBitmap;
        public Bitmap? PreviewBitmap
        {
            get => previewBitmap;
            private set => SetProperty(ref previewBitmap, value);
        }

        private string previewDimensionsText = string.Empty;
        public string PreviewDimensionsText
        {
            get => previewDimensionsText;
            private set => SetProperty(ref previewDimensionsText, value);
        }

        private string? previewErrorMessage;
        public string? PreviewErrorMessage
        {
            get => previewErrorMessage;
            private set
            {
                if (SetProperty(ref previewErrorMessage, value))
                {
                    OnPropertyChanged(nameof(HasPreviewError));
                }
            }
        }

        public bool HasPreviewError => !string.IsNullOrWhiteSpace(PreviewErrorMessage);

        public ImageEffectsViewModel(TaskSettingsImage settings, EditorCore editorCore, IViewDialogService dialogService)
        {
            this.settings = settings;
            this.editorCore = editorCore;
            _dialogService = dialogService;

            InitializeAvailableEffects();
            GeneratePreviewImage();

            var preset = settings.ImageEffectsPreset ?? ImageEffectPreset.GetDefaultPreset();
            isSyncSuspended = true;
            try
            {
                Name = string.IsNullOrWhiteSpace(preset.Name) ? "Preset" : preset.Name;
                Effects.Clear();
                foreach (var effect in preset.Effects ?? new List<ImageEffect>())
                {
                    Effects.Add(effect);
                }
                SyncEffectItemsFromEffects();
                SelectedEffect = Effects.FirstOrDefault();
            }
            finally
            {
                isSyncSuspended = false;
                SyncToSettings();
                UpdateEffectActionStates();
            }
            UpdatePreview();

            editorCore.HistoryChanged += OnHistoryChanged;
            Effects.CollectionChanged += OnEffectsCollectionChanged;
        }

        private void OnEffectsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (!_isSyncingEffectItems)
            {
                SyncEffectItemsFromEffects();
            }

            OnPropertyChanged(nameof(HasEffects));
            UpdateEffectActionStates();
            SyncToSettings();
        }

        private void SyncEffectItemsFromEffects()
        {
            _isSyncingEffectItems = true;
            try
            {
                EffectItems.Clear();
                foreach (var effect in Effects)
                {
                    EffectItems.Add(new ImageEffectListItem(effect));
                }

                SyncSelectedEffectItemFromSelectedEffect();
            }
            finally
            {
                _isSyncingEffectItems = false;
            }
        }

        private void SyncSelectedEffectItemFromSelectedEffect()
        {
            ImageEffectListItem? matching = selectedEffect == null
                ? null
                : EffectItems.FirstOrDefault(item => ReferenceEquals(item.Effect, selectedEffect));

            if (!ReferenceEquals(selectedEffectItem, matching))
            {
                selectedEffectItem = matching;
                OnPropertyChanged(nameof(SelectedEffectItem));
            }
        }

        private void UpdateEffectActionStates()
        {
            RemoveEffectCommand.NotifyCanExecuteChanged();
            DuplicateEffectCommand.NotifyCanExecuteChanged();
            MoveEffectUpCommand.NotifyCanExecuteChanged();
            MoveEffectDownCommand.NotifyCanExecuteChanged();
            ClearEffectsCommand.NotifyCanExecuteChanged();
        }

        public static string FormatEffectSummary(ImageEffect effect)
        {
            return effect switch
            {
                ResizeCanvasImageEffect c => $"Resize canvas: {c.Left}, {c.Top}, {c.Right}, {c.Bottom}",
                DrawBackgroundEffect b => b.UseGradient && b.GradientStops != null && b.GradientStops.Count >= 2
                    ? $"Background: {b.GradientType} ({b.GradientStops.Count} stops)"
                    : $"Background: {b.Color.Red}, {b.Color.Green}, {b.Color.Blue}",
                ShadowImageEffect s => $"Shadow: {s.Size}",
                BorderImageEffect b => $"Border: {b.Size}",
                OutlineImageEffect o => $"Outline: {o.Size}",
                GlowImageEffect g => $"Glow: {g.Size}",
                AutoCropImageEffect a => a.Tolerance > 0 ? $"Auto crop: {a.Tolerance}" : "Auto crop",
                _ => effect.Name
            };
        }

        /// <summary>
        /// Invoked by the view when the user wants to dismiss the modal.
        /// True = save / apply, false = cancel.
        /// </summary>
        public Action<bool>? CloseRequested { get; set; }

        private void OnEffectsChanged()
        {
            isSyncSuspended = true;
            try
            {
                SyncFromCore();
            }
            finally
            {
                isSyncSuspended = false;
                SyncToSettings();
            }
            UpdatePreview();
        }

        private void OnHistoryChanged()
        {
            CanUndo = editorCore.CanUndo;
            CanRedo = editorCore.CanRedo;
        }

        private void SyncFromCore()
        {
            SelectedEffect = Effects.FirstOrDefault();
        }

        public event EventHandler? SettingsChanged;

        public void NotifyEffectSettingsChanged()
        {
            SelectedEffectItem?.RefreshDisplayName();
            SettingsChanged?.Invoke(this, EventArgs.Empty);
        }

        private void SyncToSettings()
        {
            if (isSyncSuspended)
                return;

            if (settings.ImageEffectsPreset == null)
            {
                settings.ImageEffectsPreset = new ImageEffectPreset();
            }

            var preset = settings.ImageEffectsPreset;
            preset.Name = Name;
            preset.Effects = Effects.ToList();
            SettingsChanged?.Invoke(this, EventArgs.Empty);
        }

        private void ApplyPreset(ImageEffectPreset preset, bool updatePreview)
        {
            var effects = preset.Effects ?? new List<ImageEffect>();
            isSyncSuspended = true;
            try
            {
                Name = string.IsNullOrWhiteSpace(preset.Name) ? "Preset" : preset.Name;
            }
            finally
            {
                isSyncSuspended = false;
            }
            Effects.Clear();
            foreach (var effect in effects)
            {
                Effects.Add(effect);
            }
            SelectedEffect = Effects.FirstOrDefault();
            SyncToSettings();
            if (updatePreview)
            {
                UpdatePreview();
            }
        }

        private void InitializeAvailableEffects()
        {
            var effectTypes = typeof(ImageEffect).Assembly
                .GetTypes()
                .Where(t => !t.IsAbstract && typeof(ImageEffect).IsAssignableFrom(t))
                .Select(t =>
                {
                    var created = TryCreateEffectInstance(t, out var instance);
                    return new { Type = t, Instance = created ? instance : null };
                })
                .Where(x => x.Instance != null)
                .ToList();

            AvailableEffects = effectTypes
                .GroupBy(x => x.Instance!.Category)
                .OrderBy(x => x.Key)
                .Select(group => new EffectCategory(
                    group.Key.ToString(),
                    group.Select(x => new EffectType(x.Type, x.Instance!.Name))))
                .ToList();
        }

        private void GeneratePreviewImage()
        {
            sourcePreviewBitmap?.Dispose();
            sourcePreviewBitmap = null;

            try
            {
                sourcePreviewBitmap = new SKBitmap(PreviewWidth, PreviewHeight);
                using var canvas = new SKCanvas(sourcePreviewBitmap);

                using var cardShader = SKShader.CreateLinearGradient(
                    new SKPoint(0, 0),
                    new SKPoint(0, PreviewHeight),
                    [new SKColor(46, 46, 48), new SKColor(32, 32, 34)],
                    [0f, 1f],
                    SKShaderTileMode.Clamp);
                using var cardPaint = new SKPaint { Shader = cardShader, IsAntialias = true };
                canvas.DrawRect(0, 0, PreviewWidth, PreviewHeight, cardPaint);

                float cx = PreviewWidth / 2f;
                float cy = PreviewHeight / 2f - 4f;
                float rx = 44f;
                float ry = 22f;
                float h = 50f;

                var top = new SKPoint(cx, cy - h * 0.5f - ry);
                var right = new SKPoint(cx + rx, cy - h * 0.5f);
                var center = new SKPoint(cx, cy - h * 0.5f + ry);
                var left = new SKPoint(cx - rx, cy - h * 0.5f);
                var bottom = new SKPoint(cx, cy + h * 0.5f + ry);
                var leftBottom = new SKPoint(cx - rx, cy + h * 0.5f);
                var rightBottom = new SKPoint(cx + rx, cy + h * 0.5f);

                DrawPolygon(canvas, new SKColor(58, 179, 255), top, right, center, left);
                DrawPolygon(canvas, new SKColor(28, 134, 224), left, center, bottom, leftBottom);
                DrawPolygon(canvas, new SKColor(19, 104, 186), center, right, rightBottom, bottom);

                using var edgePaint = new SKPaint
                {
                    Color = new SKColor(180, 226, 255, 110),
                    Style = SKPaintStyle.Stroke,
                    StrokeWidth = 1.25f,
                    IsAntialias = true
                };
                using var edgeBuilder = new SKPathBuilder();
                edgeBuilder.MoveTo(top);
                edgeBuilder.LineTo(right);
                edgeBuilder.LineTo(rightBottom);
                edgeBuilder.LineTo(bottom);
                edgeBuilder.LineTo(leftBottom);
                edgeBuilder.LineTo(left);
                edgeBuilder.Close();
                using var edgePath = edgeBuilder.Detach();
                canvas.DrawPath(edgePath, edgePaint);
            }
            catch
            {
                // Ignore errors
            }
        }

        private static void DrawPolygon(SKCanvas canvas, SKColor color, params SKPoint[] points)
        {
            using var builder = new SKPathBuilder();
            builder.AddPoly(points, close: true);
            using var path = builder.Detach();
            using var paint = new SKPaint
            {
                Color = color,
                Style = SKPaintStyle.Fill,
                IsAntialias = true
            };
            canvas.DrawPath(path, paint);
        }

        public void UpdatePreview()
        {
            if (sourcePreviewBitmap == null) return;

            SKBitmap result = sourcePreviewBitmap.Copy();

            try
            {
                foreach (var effect in Effects)
                {
                    var processed = effect.Apply(result);
                    if (!ReferenceEquals(processed, result))
                    {
                        result.Dispose();
                        result = processed;
                    }
                }

                PreviewDimensionsText = $"{result.Width} \u00d7 {result.Height}";

                // Convert SKBitmap to Avalonia Bitmap
                using var data = result.Encode(SKEncodedImageFormat.Png, 100);
                using var stream = new MemoryStream();
                data.SaveTo(stream);
                stream.Position = 0;
                PreviewBitmap = new Bitmap(stream);
                PreviewErrorMessage = null;
            }
            catch (Exception ex)
            {
                PreviewDimensionsText = string.Empty;
                PreviewErrorMessage = ex.Message;
            }
            finally
            {
                result.Dispose();
            }
        }

        [RelayCommand]
        public void RefreshPreview()
        {
            UpdatePreview();
        }

        [RelayCommand]
        public void Undo()
        {
            editorCore.Undo();
        }

        [RelayCommand]
        public void Redo()
        {
            editorCore.Redo();
        }

        [RelayCommand]
        public void ToggleEffect(ImageEffect? effect)
        {
            if (effect == null) return;
            UpdatePreview();
            SyncToSettings();
        }

        [RelayCommand]
        public void AddEffect(Type effectType)
        {
            TryAddEffectType(effectType);
        }

        private bool TryAddEffectType(Type effectType)
        {
            if (TryCreateEffectInstance(effectType, out var effect) && effect != null)
            {
                Effects.Add(effect);
                SelectedEffect = Effects.LastOrDefault();
                UpdatePreview();
                SyncToSettings();
                return true;
            }

            return false;
        }

        private bool TryAddEffect(ImageEffect effect)
        {
            EnsurePreviewVisibleDefaults(effect);
            Effects.Add(effect);
            SelectedEffect = Effects.LastOrDefault();
            UpdatePreview();
            SyncToSettings();
            return true;
        }

        [RelayCommand]
    public async Task OpenEffectBrowserDialogAsync()
    {
            await _dialogService.ShowImageEffectsBrowserAsync(this);
    }

        public bool TryAddEffectByBrowserId(string effectId)
        {
            if (string.IsNullOrWhiteSpace(effectId))
            {
                return false;
            }

            if (BrowserEffectIdToTypeMap.TryGetValue(effectId, out var effectType))
            {
                return TryAddEffectType(effectType);
            }

            return false;
        }

        public bool TryAddRotate90ClockwiseEffect() => TryAddEffect(RotateImageEffect.Clockwise90);

        public bool TryAddRotate90CounterClockwiseEffect() => TryAddEffect(RotateImageEffect.CounterClockwise90);

        public bool TryAddRotate180Effect() => TryAddEffect(RotateImageEffect.Rotate180);

        public bool TryAddRotateCustomEffect() => TryAddEffect(RotateImageEffect.Custom(0f));

        public bool TryAddFlipHorizontalEffect() => TryAddEffect(FlipImageEffect.Horizontal);

        public bool TryAddFlipVerticalEffect() => TryAddEffect(FlipImageEffect.Vertical);

        private static readonly Dictionary<string, Type> BrowserEffectIdToTypeMap = CreateBrowserEffectIdToTypeMap();

        private static Dictionary<string, Type> CreateBrowserEffectIdToTypeMap()
        {
            var map = new Dictionary<string, Type>(StringComparer.OrdinalIgnoreCase);

            foreach (var type in typeof(ImageEffect).Assembly
                .GetTypes()
                .Where(t => !t.IsAbstract && typeof(ImageEffect).IsAssignableFrom(t)))
            {
                AddBrowserEffectTypeAlias(map, NormalizeBrowserEffectId(type.Name), type);
                AddBrowserEffectTypeAlias(map, NormalizeBrowserEffectId(RemoveEffectTypeSuffix(type.Name)), type);

                if (TryCreateEffectInstance(type, out var effect) && effect != null)
                {
                    AddBrowserEffectTypeAlias(map, NormalizeBrowserEffectId(effect.Name), type);
                }
            }

            // Browser IDs that intentionally point to shared effect implementations.
            AddBrowserEffectTypeAlias(map, "rotate", typeof(RotateImageEffect));
            AddBrowserEffectTypeAlias(map, "auto_crop_image", typeof(AutoCropImageEffect));
            AddBrowserEffectTypeAlias(map, "resize_image", typeof(ResizeImageEffect));
            AddBrowserEffectTypeAlias(map, "flip", typeof(FlipImageEffect));
            AddBrowserEffectTypeAlias(map, "draw_background", typeof(DrawBackgroundEffect));
            AddBrowserEffectTypeAlias(map, "draw_background_image", typeof(DrawBackgroundImageEffect));
            AddBrowserEffectTypeAlias(map, "draw_checkerboard", typeof(DrawCheckerboardEffect));
            AddBrowserEffectTypeAlias(map, "draw_image", typeof(DrawImageEffect));
            AddBrowserEffectTypeAlias(map, "draw_particles", typeof(DrawParticlesEffect));
            AddBrowserEffectTypeAlias(map, "draw_text", typeof(DrawTextEffect));

            // Browser-only actions not represented by task preset effects.
            map.Remove("crop_image");
            map.Remove("resize_canvas");

            return map;
        }

        private static void AddBrowserEffectTypeAlias(Dictionary<string, Type> map, string id, Type type)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                return;
            }

            map[id] = type;
        }

        private static string RemoveEffectTypeSuffix(string value)
        {
            if (value.EndsWith("ImageEffect", StringComparison.Ordinal))
            {
                return value[..^"ImageEffect".Length];
            }

            if (value.EndsWith("Effect", StringComparison.Ordinal))
            {
                return value[..^"Effect".Length];
            }

            return value;
        }

        private static string NormalizeBrowserEffectId(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            return EffectItem.NormalizeEffectId(value);
        }

        private void EnsurePreviewVisibleDefaults(ImageEffect effect)
        {
            if (sourcePreviewBitmap == null)
            {
                return;
            }

            if (HasPreviewImpact(effect))
            {
                return;
            }

            ApplyVisibleDefaultsHeuristic(effect);
        }

        private bool HasPreviewImpact(ImageEffect effect)
        {
            if (sourcePreviewBitmap == null)
            {
                return true;
            }

            using var source = sourcePreviewBitmap.Copy();
            SKBitmap? processed = null;

            try
            {
                processed = effect.Apply(source);
                return !AreBitmapsEqual(source, processed);
            }
            catch
            {
                return false;
            }
            finally
            {
                if (processed != null && !ReferenceEquals(processed, source))
                {
                    processed.Dispose();
                }
            }
        }

        private static bool AreBitmapsEqual(SKBitmap left, SKBitmap right)
        {
            if (left.Width != right.Width || left.Height != right.Height)
            {
                return false;
            }

            for (int y = 0; y < left.Height; y++)
            {
                for (int x = 0; x < left.Width; x++)
                {
                    if (left.GetPixel(x, y) != right.GetPixel(x, y))
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        private static void ApplyVisibleDefaultsHeuristic(ImageEffect effect)
        {
            var properties = effect.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.CanRead && p.CanWrite)
                .ToArray();

            foreach (var property in properties)
            {
                try
                {
                    object? value = property.GetValue(effect);
                    var propertyType = property.PropertyType;
                    string name = property.Name;

                    if (propertyType == typeof(bool) && value is bool boolValue && !boolValue)
                    {
                        if (IsToggleLikeProperty(name))
                        {
                            property.SetValue(effect, true);
                        }

                        continue;
                    }

                    if (propertyType.IsEnum)
                    {
                        var current = value != null ? Convert.ToInt64(value) : 0;
                        if (current == 0)
                        {
                            var enumValues = Enum.GetValues(propertyType);
                            foreach (var enumValue in enumValues)
                            {
                                if (Convert.ToInt64(enumValue) != 0)
                                {
                                    property.SetValue(effect, enumValue);
                                    break;
                                }
                            }
                        }

                        continue;
                    }

                    if (propertyType == typeof(SKColor) && value is SKColor color && color.Alpha == 0)
                    {
                        property.SetValue(effect, SKColors.Black);
                        continue;
                    }

                    if (IsNumericType(propertyType))
                    {
                        double numeric = value != null ? Convert.ToDouble(value) : 0d;
                        if (Math.Abs(numeric) > double.Epsilon)
                        {
                            continue;
                        }

                        double fallback = GetNumericFallbackForProperty(name);
                        object converted = Convert.ChangeType(fallback, propertyType);
                        property.SetValue(effect, converted);
                    }
                }
                catch
                {
                    // Ignore per-property conversion issues and keep best-effort defaults.
                }
            }
        }

        private static bool IsNumericType(Type type)
        {
            return type == typeof(byte) || type == typeof(sbyte) ||
                   type == typeof(short) || type == typeof(ushort) ||
                   type == typeof(int) || type == typeof(uint) ||
                   type == typeof(long) || type == typeof(ulong) ||
                   type == typeof(float) || type == typeof(double) ||
                   type == typeof(decimal);
        }

        private static bool IsToggleLikeProperty(string propertyName)
        {
            return propertyName.Contains("Top", StringComparison.OrdinalIgnoreCase) ||
                   propertyName.Contains("Right", StringComparison.OrdinalIgnoreCase) ||
                   propertyName.Contains("Bottom", StringComparison.OrdinalIgnoreCase) ||
                   propertyName.Contains("Left", StringComparison.OrdinalIgnoreCase) ||
                   propertyName.Contains("Horizontal", StringComparison.OrdinalIgnoreCase) ||
                   propertyName.Contains("Vertical", StringComparison.OrdinalIgnoreCase) ||
                   propertyName.Contains("Curved", StringComparison.OrdinalIgnoreCase) ||
                   propertyName.Contains("Outline", StringComparison.OrdinalIgnoreCase) ||
                   propertyName.Contains("Enabled", StringComparison.OrdinalIgnoreCase) ||
                   propertyName.Contains("Enable", StringComparison.OrdinalIgnoreCase);
        }

        private static double GetNumericFallbackForProperty(string propertyName)
        {
            if (propertyName.Contains("Angle", StringComparison.OrdinalIgnoreCase))
                return 15;
            if (propertyName.Contains("Opacity", StringComparison.OrdinalIgnoreCase))
                return 60;
            if (propertyName.Contains("Strength", StringComparison.OrdinalIgnoreCase))
                return 60;
            if (propertyName.Contains("Intensity", StringComparison.OrdinalIgnoreCase))
                return 60;
            if (propertyName.Contains("Threshold", StringComparison.OrdinalIgnoreCase))
                return 50;
            if (propertyName.Contains("Radius", StringComparison.OrdinalIgnoreCase))
                return 8;
            if (propertyName.Contains("Size", StringComparison.OrdinalIgnoreCase))
                return 8;
            if (propertyName.Contains("Depth", StringComparison.OrdinalIgnoreCase))
                return 8;
            if (propertyName.Contains("Range", StringComparison.OrdinalIgnoreCase))
                return 24;
            if (propertyName.Contains("Offset", StringComparison.OrdinalIgnoreCase))
                return 8;
            if (propertyName.Contains("Width", StringComparison.OrdinalIgnoreCase))
                return 64;
            if (propertyName.Contains("Height", StringComparison.OrdinalIgnoreCase))
                return 64;
            if (propertyName.Contains("Percentage", StringComparison.OrdinalIgnoreCase))
                return 25;
            if (propertyName.Contains("Alpha", StringComparison.OrdinalIgnoreCase))
                return 80;
            if (propertyName.Contains("Scale", StringComparison.OrdinalIgnoreCase))
                return 4;

            return 1;
        }

        private static bool TryCreateEffectInstance(Type effectType, out ImageEffect? effect)
        {
            effect = null;

            try
            {
                if (Activator.CreateInstance(effectType) is ImageEffect defaultEffect)
                {
                    effect = defaultEffect;
                    return true;
                }
            }
            catch
            {
                // Fall back to known effect constructors without parameterless overloads.
            }

            if (effectType == typeof(RotateImageEffect))
            {
                effect = RotateImageEffect.Custom(0f);
                return true;
            }

            if (effectType == typeof(TornEdgeImageEffect))
            {
                effect = new TornEdgeImageEffect(8, 24, top: true, right: true, bottom: true, left: true, curved: true);
                return true;
            }

            if (effectType == typeof(ReflectionImageEffect))
            {
                effect = new ReflectionImageEffect(25, 80, 0, 0, skew: false, skewSize: 0);
                return true;
            }

            if (effectType == typeof(ShadowImageEffect))
            {
                effect = new ShadowImageEffect(50, 8, SKColors.Black, 0, 0, autoResize: true);
                return true;
            }

            if (effectType == typeof(SliceImageEffect))
            {
                effect = new SliceImageEffect(8, 24, 4, 16);
                return true;
            }

            if (effectType == typeof(OutlineImageEffect))
            {
                effect = new OutlineImageEffect(2, 0, outlineOnly: false, SKColors.Black);
                return true;
            }

            if (effectType == typeof(GlowImageEffect))
            {
                effect = new GlowImageEffect(6, 60, SKColors.White, 0, 0, autoResize: true);
                return true;
            }

            if (effectType == typeof(BorderImageEffect))
            {
                effect = new BorderImageEffect(EditorImageHelpers.BorderType.Outside, 2, EditorImageHelpers.DashStyle.Solid, SKColors.Black);
                return true;
            }

            return false;
        }

        [RelayCommand(CanExecute = nameof(HasSelectedEffect))]
        public void RemoveEffect()
        {
            if (SelectedEffect == null)
            {
                return;
            }

            int index = Effects.IndexOf(SelectedEffect);
            Effects.Remove(SelectedEffect);

            if (Effects.Count > 0)
            {
                int nextIndex = Math.Clamp(index, 0, Effects.Count - 1);
                SelectedEffect = Effects[nextIndex];
            }
            else
            {
                SelectedEffect = null;
            }

            UpdatePreview();
            SyncToSettings();
        }

        [RelayCommand(CanExecute = nameof(HasSelectedEffect))]
        public void DuplicateEffect()
        {
            if (SelectedEffect == null)
            {
                return;
            }

            ImageEffect? clone = ImageEffectPresetSerializer.CloneEffect(SelectedEffect);
            if (clone == null)
            {
                return;
            }

            int index = Effects.IndexOf(SelectedEffect);
            int insertIndex = index >= 0 ? index + 1 : Effects.Count;
            Effects.Insert(insertIndex, clone);
            SelectedEffect = clone;
            UpdatePreview();
            SyncToSettings();
        }

        private bool CanMoveEffectUp() => SelectedEffect != null && Effects.IndexOf(SelectedEffect) > 0;

        [RelayCommand(CanExecute = nameof(CanMoveEffectUp))]
        public void MoveEffectUp() => MoveSelectedEffect(-1);

        private bool CanMoveEffectDown()
        {
            if (SelectedEffect == null)
            {
                return false;
            }

            int index = Effects.IndexOf(SelectedEffect);
            return index >= 0 && index < Effects.Count - 1;
        }

        [RelayCommand(CanExecute = nameof(CanMoveEffectDown))]
        public void MoveEffectDown() => MoveSelectedEffect(1);

        private void MoveSelectedEffect(int delta)
        {
            if (SelectedEffect == null)
            {
                return;
            }

            int index = Effects.IndexOf(SelectedEffect);
            int targetIndex = index + delta;
            if (index < 0 || targetIndex < 0 || targetIndex >= Effects.Count)
            {
                return;
            }

            ImageEffect moving = SelectedEffect;
            Effects.Move(index, targetIndex);
            SelectedEffect = moving;
            UpdatePreview();
            SyncToSettings();
        }

        [RelayCommand(CanExecute = nameof(HasEffects))]
        public void ClearEffects()
        {
            if (Effects.Count == 0)
            {
                return;
            }

            Effects.Clear();
            SelectedEffect = null;
            UpdatePreview();
            SyncToSettings();
        }

        [RelayCommand]
        public async Task SavePresetAsync()
        {
            if (Effects == null)
                return;

            string suggestedFileName = string.IsNullOrWhiteSpace(Name) ? "Preset.xsie" : $"{Name}.xsie";
            var filters = new[] { "*.xsie", "*.sxie" };
            
            var filePath = await _dialogService.ShowSaveFilePickerAsync("Save Image Effects Preset", suggestedFileName, "xsie", filters);
            if (string.IsNullOrWhiteSpace(filePath))
                return;

            var extension = Path.GetExtension(filePath).ToLowerInvariant();

            var presetToSave = new ImageEffectPreset
            {
                Name = Name,
                Effects = Effects.ToList()
            };

            try
            {
                if (extension == ".sxie")
                {
                    var result = LegacyImageEffectExporter.ExportSxieFile(filePath, presetToSave.Name, presetToSave.Effects);
                    if (!result.Success)
                    {
                        DebugHelper.WriteLine($"[ImageEffects] Legacy export failed: {result.ErrorMessage}");
                    }
                }
                else
                {
                    if (extension != ".xsie")
                    {
                        filePath = $"{filePath}.xsie";
                    }

                    ImageEffectPresetSerializer.SaveXsieFile(filePath, presetToSave);
                }
            }
            catch (Exception ex)
            {
                DebugHelper.WriteException(ex, "Failed to save image effects preset.");
            }
        }

        [RelayCommand]
        public async Task ImportEffectsAsync()
        {
            var preset = await LoadPresetFromPickerAsync("Import Image Effects");
            if (preset == null)
                return;

            ApplyPreset(preset, updatePreview: true);
        }

        private async Task<ImageEffectPreset?> LoadPresetFromPickerAsync(string title)
        {
            var filters = new[] { "*.xsie", "*.sxie" };
            var filePath = await _dialogService.ShowFilePickerAsync(title, filters);
            if (string.IsNullOrWhiteSpace(filePath))
                return null;

            return ImageEffectPresetImporter.LoadPresetFile(filePath);
        }

    }

    public sealed class ImageEffectListItem : ViewModelBase
    {
        public ImageEffect Effect { get; }

        public string DisplayName => ImageEffectsViewModel.FormatEffectSummary(Effect);

        public ImageEffectListItem(ImageEffect effect)
        {
            Effect = effect ?? throw new ArgumentNullException(nameof(effect));
        }

        public void RefreshDisplayName() => OnPropertyChanged(nameof(DisplayName));
    }

    public class EffectCategory
    {
        public string Name { get; }
        public List<EffectType> Effects { get; }

        public EffectCategory(string name, params Type[] types)
        {
            Name = name;
            Effects = types.Select(t => new EffectType(t)).ToList();
        }

        public EffectCategory(string name, IEnumerable<EffectType> effects)
        {
            Name = name;
            Effects = effects.ToList();
        }
    }

    public class EffectType
    {
        public string Name { get; }
        public Type Type { get; }

        public EffectType(Type type, string? displayName = null)
        {
            Type = type;

            if (!string.IsNullOrWhiteSpace(displayName))
            {
                Name = displayName;
                return;
            }

            string? name = null;
            try
            {
                if (Activator.CreateInstance(type) is ImageEffect effect)
                {
                    name = effect.Name;
                }
            }
            catch
            {
            }

            Name = name ?? ShareX.ImageEditor.Core.ImageEffects.Helpers.TypeExtensions.GetDescription(type) ?? type.Name;
        }
    }
}

