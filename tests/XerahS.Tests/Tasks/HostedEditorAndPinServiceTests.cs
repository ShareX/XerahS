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
using System.Reflection;
using NUnit.Framework;
using SkiaSharp;
using XerahS.Core;
using XerahS.Core.Hotkeys;
using XerahS.Core.Tasks.Processors;
using XerahS.Platform.Abstractions;

namespace XerahS.Tests.Tasks;

[TestFixture]
[NonParallelizable]
public sealed class HostedEditorAndPinServiceTests
{
    private Func<IHostedCaptureEngine?> _origEngine = null!;
    private Func<bool> _origIsLinux = null!;
    private Func<LinuxAnnotationEditor> _origEditorSetting = null!;
    private Func<bool> _origQuickCopySetting = null!;
    private string _tempDir = string.Empty;

    [SetUp]
    public void SetUp()
    {
        PlatformServices.Reset();
        _origEngine = HostedEditorAndPinService.EngineProvider;
        _origIsLinux = HostedEditorAndPinService.IsLinux;
        _origEditorSetting = HostedEditorAndPinService.EditorSettingProvider;
        _origQuickCopySetting = HostedEditorAndPinService.QuickCopyAndDiscardSettingProvider;

        HostedEditorAndPinService.IsLinux = () => true;
        HostedEditorAndPinService.EditorSettingProvider = () => LinuxAnnotationEditor.OmaSnap;
        HostedEditorAndPinService.QuickCopyAndDiscardSettingProvider = () => false;

        _tempDir = Path.Combine(Path.GetTempPath(), $"xerahs-hosted-editor-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    [TearDown]
    public void TearDown()
    {
        HostedEditorAndPinService.EngineProvider = _origEngine;
        HostedEditorAndPinService.IsLinux = _origIsLinux;
        HostedEditorAndPinService.EditorSettingProvider = _origEditorSetting;
        HostedEditorAndPinService.QuickCopyAndDiscardSettingProvider = _origQuickCopySetting;
        PlatformServices.Reset();

        try
        {
            Directory.Delete(_tempDir, recursive: true);
        }
        catch
        {
        }
    }

    [Test]
    public async Task TryAnnotateAsync_ForwardsMonitorRegionAndOptInSetting()
    {
        string outputPng = WriteTestPng(4, 4, SKColors.Green);
        var engine = new StubHostedCaptureEngine(new HostedCaptureResult
        {
            Status = HostedCaptureStatus.Ok,
            ImagePath = outputPng,
            Action = "both"
        });
        HostedEditorAndPinService.EngineProvider = () => engine;
        HostedEditorAndPinService.QuickCopyAndDiscardSettingProvider = () => true;

        using var input = new SKBitmap(2, 2);
        var region = new Rectangle(100, 1200, 400, 300);

        HostedAnnotationOutcome outcome = await HostedEditorAndPinService.TryAnnotateAsync(
            input, monitor: "HDMI-A-1", captureRegion: region);

        Assert.Multiple(() =>
        {
            Assert.That(outcome.Handled, Is.True);
            Assert.That(outcome.Discard, Is.False);
            Assert.That(outcome.CopyOnly, Is.False);
            Assert.That(outcome.Annotated?.Width, Is.EqualTo(4));
            Assert.That(engine.LastAnnotateOptions?.Monitor, Is.EqualTo("HDMI-A-1"));
            Assert.That(engine.LastAnnotateOptions?.CaptureRegion, Is.EqualTo(region));
            Assert.That(engine.LastAnnotateOptions?.ClickToCopy, Is.True);
            Assert.That(engine.LastAnnotateOptions?.EscDiscards, Is.True);
        });
        outcome.Annotated?.Dispose();
    }

    [Test]
    public async Task CaptureJobProcessor_OmaSnapDiscard_StopsWorkflowWithoutCopySaveOrUpload()
    {
        var engine = new StubHostedCaptureEngine(HostedCaptureResult.Cancelled(discard: true));
        HostedEditorAndPinService.EngineProvider = () => engine;

        var clipboard = new RecordingClipboard();
        InitializePlatformWithClipboard(clipboard);

        using var bitmap = new SKBitmap(8, 8);
        var settings = new TaskSettings
        {
            AfterCaptureJob = AfterCaptureTasks.AnnotateMedia |
                              AfterCaptureTasks.SaveImageToFile |
                              AfterCaptureTasks.CopyImageToClipboard |
                              AfterCaptureTasks.UploadImageToHost
        };
        var info = new TaskInfo(settings)
        {
            Job = TaskJob.Job,
            Metadata = new TaskMetadata(bitmap)
            {
                CapturedMonitor = "DP-2",
                CapturedRegion = new Rectangle(10, 20, 300, 200)
            }
        };

        bool shouldContinue = await new CaptureJobProcessor().ProcessAsync(info, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(shouldContinue, Is.False);
            Assert.That(clipboard.CopiedImageCount, Is.EqualTo(0));
            Assert.That(info.FilePath, Is.Empty);
            Assert.That(engine.LastAnnotateOptions?.Monitor, Is.EqualTo("DP-2"));
        });
    }

    [Test]
    public async Task CaptureJobProcessor_OmaSnapCopyOnly_SkipsSaveAndUploadAndCopiesImage()
    {
        string outputPng = WriteTestPng(12, 6, SKColors.Blue);
        var engine = new StubHostedCaptureEngine(new HostedCaptureResult
        {
            Status = HostedCaptureStatus.Ok,
            ImagePath = outputPng,
            Action = "copy"
        });
        HostedEditorAndPinService.EngineProvider = () => engine;
        HostedEditorAndPinService.QuickCopyAndDiscardSettingProvider = () => true;

        var clipboard = new RecordingClipboard();
        InitializePlatformWithClipboard(clipboard);

        using var bitmap = new SKBitmap(8, 8);
        var settings = new TaskSettings
        {
            // Even when CopyImageToClipboard is NOT initially set, copy-only forces clipboard
            // and skips save/upload.
            AfterCaptureJob = AfterCaptureTasks.AnnotateMedia |
                              AfterCaptureTasks.SaveImageToFile |
                              AfterCaptureTasks.UploadImageToHost
        };
        var info = new TaskInfo(settings)
        {
            Job = TaskJob.Job,
            FilePath = Path.Combine(_tempDir, "preexisting.png"),
            Metadata = new TaskMetadata(bitmap)
        };

        bool shouldContinue = await new CaptureJobProcessor().ProcessAsync(info, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(shouldContinue, Is.True);
            Assert.That(clipboard.CopiedImageCount, Is.EqualTo(1));
            Assert.That(clipboard.LastImageWidth, Is.EqualTo(12));
            Assert.That(info.FilePath, Is.Empty);
            Assert.That(info.IsUploadJob, Is.False);
            Assert.That(settings.AfterCaptureJob, Is.EqualTo(AfterCaptureTasks.CopyImageToClipboard));
        });
    }

    [Test]
    public async Task WorkflowRun_OmaSnapCopyOnly_LeavesSavedWorkflowUnchanged()
    {
        const AfterCaptureTasks configured = AfterCaptureTasks.AnnotateMedia |
                                             AfterCaptureTasks.SaveImageToFile |
                                             AfterCaptureTasks.UploadImageToHost;
        var engine = new StubHostedCaptureEngine(new HostedCaptureResult
        {
            Status = HostedCaptureStatus.Ok,
            ImagePath = WriteTestPng(12, 6, SKColors.Blue),
            Action = "copy"
        });
        HostedEditorAndPinService.EngineProvider = () => engine;
        HostedEditorAndPinService.QuickCopyAndDiscardSettingProvider = () => true;
        InitializePlatformWithClipboard(new RecordingClipboard());

        var workflow = new WorkflowSettings();
        workflow.TaskSettings.AfterCaptureJob = configured;
        workflow.TaskSettings.AfterUploadJob = AfterUploadTasks.CopyURLToClipboard;

        using var bitmap = new SKBitmap(8, 8);
        TaskSettings run = XerahS.Core.Helpers.TaskHelpers.CreateRunSettings(workflow)!;
        var info = new TaskInfo(run)
        {
            Job = TaskJob.Job,
            Metadata = new TaskMetadata(bitmap)
        };
        await new CaptureJobProcessor().ProcessAsync(info, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(run.AfterCaptureJob, Is.EqualTo(AfterCaptureTasks.CopyImageToClipboard));
            Assert.That(workflow.TaskSettings.AfterCaptureJob, Is.EqualTo(configured));
            Assert.That(workflow.TaskSettings.AfterUploadJob, Is.EqualTo(AfterUploadTasks.CopyURLToClipboard));
        });
    }

    [Test]
    public async Task TryAnnotateAsync_CopyWithoutOptIn_KeepsConfiguredTasks()
    {
        var engine = new StubHostedCaptureEngine(new HostedCaptureResult
        {
            Status = HostedCaptureStatus.Ok,
            ImagePath = WriteTestPng(4, 4, SKColors.Green),
            Action = "copy"
        });
        HostedEditorAndPinService.EngineProvider = () => engine;

        using var input = new SKBitmap(2, 2);
        HostedAnnotationOutcome outcome = await HostedEditorAndPinService.TryAnnotateAsync(input);

        Assert.That(outcome.Handled, Is.True);
        Assert.That(outcome.CopyOnly, Is.False);
        outcome.Annotated?.Dispose();
    }

    [Test]
    public async Task CaptureJobProcessor_OmaSnapDefaultCancel_KeepsOriginalAndContinues()
    {
        var engine = new StubHostedCaptureEngine(HostedCaptureResult.Cancelled(discard: false));
        HostedEditorAndPinService.EngineProvider = () => engine;

        var clipboard = new RecordingClipboard();
        InitializePlatformWithClipboard(clipboard);

        using var bitmap = new SKBitmap(10, 5);
        var settings = new TaskSettings
        {
            AfterCaptureJob = AfterCaptureTasks.AnnotateMedia | AfterCaptureTasks.CopyImageToClipboard
        };
        var info = new TaskInfo(settings)
        {
            Job = TaskJob.Job,
            Metadata = new TaskMetadata(bitmap)
        };

        bool shouldContinue = await new CaptureJobProcessor().ProcessAsync(info, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(shouldContinue, Is.True);
            Assert.That(clipboard.CopiedImageCount, Is.EqualTo(1));
            Assert.That(clipboard.LastImageWidth, Is.EqualTo(10));
            Assert.That(engine.LastAnnotateOptions?.ClickToCopy, Is.False);
            Assert.That(engine.LastAnnotateOptions?.EscDiscards, Is.False);
        });
    }

    private string WriteTestPng(int width, int height, SKColor color)
    {
        string path = Path.Combine(_tempDir, $"out-{Guid.NewGuid():N}.png");
        using var bmp = new SKBitmap(width, height);
        bmp.Erase(color);
        using var data = bmp.Encode(SKEncodedImageFormat.Png, 100);
        using var stream = File.Create(path);
        data.SaveTo(stream);
        return path;
    }

    private static void InitializePlatformWithClipboard(IClipboardService clipboard)
    {
        PlatformServices.Initialize(
            CreateStub<IPlatformInfo>(),
            CreateStub<IScreenService>(),
            clipboard,
            CreateStub<IWindowService>(),
            CreateStub<IScreenCaptureService>(),
            CreateStub<IHotkeyService>(),
            CreateStub<IInputService>(),
            CreateStub<IFontService>(),
            CreateStub<IStartupService>(),
            CreateStub<ISystemService>(),
            CreateStub<IDiagnosticService>());
    }

    private static T CreateStub<T>() where T : class => DispatchProxy.Create<T, NoOpProxy>();

    private class NoOpProxy : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => null;
    }

    private sealed class StubHostedCaptureEngine : IHostedCaptureEngine
    {
        private readonly HostedCaptureResult _annotateResult;

        public StubHostedCaptureEngine(HostedCaptureResult annotateResult)
        {
            _annotateResult = annotateResult;
        }

        public HostedAnnotateOptions? LastAnnotateOptions { get; private set; }

        public string EngineId => "omasnap";

        public HostedCaptureEngineStatus CurrentStatus =>
            new(true, "omasnap", "1.27.0", "OmaSnap 1.27.0 · Hyprland · ready");

        public Task<HostedCaptureEngineStatus> GetStatusAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(CurrentStatus);

        public Task<HostedCaptureResult> CaptureAsync(HostedCaptureRequest request, CancellationToken cancellationToken = default) =>
            Task.FromResult(HostedCaptureResult.Unavailable("not used"));

        public Task<HostedCaptureResult> AnnotateAsync(string imagePath, string editor = "overlay", CancellationToken cancellationToken = default) =>
            AnnotateAsync(imagePath, new HostedAnnotateOptions { Editor = editor }, cancellationToken);

        public Task<HostedCaptureResult> AnnotateAsync(string imagePath, HostedAnnotateOptions options, CancellationToken cancellationToken = default)
        {
            LastAnnotateOptions = options;
            return Task.FromResult(_annotateResult);
        }

        public Task<bool> PinAsync(string imagePath, IReadOnlyList<string>? uploadCommand = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(false);

        public void Release(HostedCaptureResult result)
        {
        }
    }

    private sealed class RecordingClipboard : IClipboardService
    {
        public int CopiedImageCount { get; private set; }
        public int LastImageWidth { get; private set; }

        public void Clear() { }
        public bool ContainsText() => false;
        public bool ContainsImage() => CopiedImageCount > 0;
        public bool ContainsFileDropList() => false;
        public string? GetText() => null;
        public void SetText(string text) { }
        public SKBitmap? GetImage() => null;
        public void SetImage(SKBitmap image)
        {
            CopiedImageCount++;
            LastImageWidth = image.Width;
        }
        public string[]? GetFileDropList() => null;
        public void SetFileDropList(string[] files) { }
        public object? GetData(string format) => null;
        public void SetData(string format, object data) { }
        public bool ContainsData(string format) => false;
        public Task<string?> GetTextAsync() => Task.FromResult<string?>(null);
        public Task SetTextAsync(string text) => Task.CompletedTask;
    }
}
