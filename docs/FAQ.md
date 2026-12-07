### How to pronounce XerahS?

XerahS is pronounced **ZERR-ahs** with IPA **/ˈzɛr.ɑːs/** and sounds like *Zer* from Xerox plus *ahs* as in glass or class.

Listen to the pronunciation sample: [XerahS.wav](https://xerahs.com/assets/XerahS.wav)

Audio sample provided by [@CubityFirst](https://github.com/CubityFirst).

---

### How is XerahS different from ShareX Classic?

XerahS is a cross-platform rewrite reimagined for modern workflows and AI-assisted development. [ShareX Classic](https://github.com/ShareX/ShareX-Classic) is the original Windows application, still maintained on the 21.x line.

| Feature | XerahS | ShareX Classic |
| :--- | :--- | :--- |
| **Operating System** | **Windows, Linux, macOS** | Windows only |
| **Development** | **Agentic Coding** (AI-First) | Traditional manual coding |
| **Architecture** | **Plugin-based** (Destinations) | Monolithic |
| **UI Framework** | **Avalonia UI** (Modern XAML) | **Windows Forms** |
| **Core Framework** | **.NET 11** | .NET 11 (Windows) |
| **Rendering** | GPU Accelerated (SkiaSharp) | CPU Based (GDI+) |
| **Workflows** | Zero-Inheritance (Isolated) | Inheritance-based (Profiles) |
| **Philosophy** | Modern, Experimental, Community-Driven | Feature-Rich, Battle-Tested, Stable |

XerahS came first. It started in December 2025 as an Avalonia UI app with SkiaSharp rendering and a platform abstraction layer, and ShareX adopted the same approach from v22, released in October 2026. ShareX is still Windows only in v22; v23 brings Linux and macOS and moves the interface to GPUI (not released yet). ShareX Classic stays on the 21.x line for anyone who wants the original Windows application.

---

### How is image rendering handled? Is it hardware accelerated?

Yes, XerahS uses **Avalonia UI**, which is fully hardware-accelerated via Skia/Direct2D/Metal depending on your OS.

*   **No more GDI+ Bottlenecks:** We do not use legacy Windows GDI rendering.
*   **Optimized Pipeline:** As of January 2026, we have refactored the image pipeline to use direct memory copies (`memcpy`) instead of expensive stream-based encoding.
    *   *Before:* Interactions could trigger costly PNG encode/decode cycles.
    *   *After:* Interactions manipulate raw pixel memory directly.
*   **Result:** Large 4K+ images render and update instantly without stalling the UI thread, maintaining a smooth 60+ FPS even on high-resolution displays.

---

### Why do workflows have unique settings instead of inheriting from a Default?

XerahS adopts a "Zero Inheritance" policy for workflows to reduce cognitive load and configuration errors.

*   **Simplicity:** Each workflow is a self-contained unit. You never need to look elsewhere to understand what a specific hotkey or task will do.
*   **No "Inheritance" Confusion:** In the legacy model, users often struggled to remember which setting was inherited from "Default," which was overridden by a "Profile," and which was specific to a "Task."
*   **Explicit Configuration:** All settings are unique to the workflow. Changing a setting in one workflow is guaranteed to never affect another workflow.

---

### macOS: Why don't global hotkeys work?

macOS requires Accessibility permission for global key monitoring. Open `System Settings` → `Privacy & Security` → `Accessibility` (named `Device Control and Data Access` on macOS 27 and later) and allow the ShareX Ava app (bundle or `dotnet run`). Restart the app after granting permission. Hotkeys are powered by SharpHook; without Accessibility, it cannot receive events.

---

### Why use SkiaSharp instead of `System.Drawing` or Avalonia's native `Bitmap`?

ShareX Classic (WinForms) and XerahS represent two different eras of .NET development. The decision to use **SkiaSharp** is driven by cross-platform compatibility, performance, and maintainability.

#### 1. The "Old Way" (ShareX Classic)

ShareX Classic relies on `System.Drawing` (GDI+) and extensive custom C# algorithms for image processing.
To achieve performance, it often bypasses GDI+ limitations by using **Unsafe Code**:

*   **Raw Pointer Arithmetic:** It uses `LockBits` and `unsafe` blocks to maniuplate pixels directly in memory.
*   **Manual Algorithms:** Effects like Blur or Edge Detection are implemented as complex $O(N^2)$ loops iterating over pointers.
*   **Maintenance Burden:** This requires maintaining thousands of lines of low-level C# math that is hard to debug and optimize.
*   **Platform Limit:** `System.Drawing` is Windows-only (GDI+).

#### 2. The "New Way" (XerahS)

XerahS is a cross-platform application (Windows, Linux, macOS) running on .NET 11.
We use **SkiaSharp**, which is a .NET binding for Google's Skia graphics engine (the same engine used by Chrome, Android, and Flutter).

*   **Hardware Acceleration:** Skia automatically utilizes SIMD (AVX2/Neon) and GPU acceleration where possible.
*   **High-Level API:** Complex effects are one-liners.
    *   *Legacy:* 50 lines of unsafe pointer loops for a Box Blur.
    *   *SkiaSharp:* `paint.ImageFilter = SKImageFilter.CreateBlur(radius, radius);`
*   **Headless Processing:** SkiaSharp allows robust image manipulation (`SKCanvas`, `SKBitmap`) without requiring a UI thread or Dispatcher, making it ideal for background "After Capture" tasks.
*   **True Cross-Platform:** It renders identically on all supported operating systems.

Use `SkiaSharp` for **editing, processing, and saving** images.

---

### Why does a "Share this screen" dialog appear on Linux?

This happens if you have disabled **"Use modern capture"** in settings but are running on a secure Wayland compositor (like GNOME 42+ or KDE Plasma 6).

*   **Modern Capture (Enabled):** Uses the system's native screenshot UI. It is secure and doesn't require extra permissions, but lacks the ShareX-inspired (now XerahS) custom crosshair/magnifier.
*   **Legacy Capture (Disabled):** Uses XerahS's custom `OverlayWindow`. To draw this overlay on top of your screen, the app must first **capture the entire specific screen** to use as a background.
    *   **Security Block:** Most modern Wayland systems block apps from silently capturing the screen.
    *   **The Dialog:** The OS forces you to explicitly allow the capture via the portal dialog.
*   **Solution (Smart Fallback):** XerahS detects if silent capture is blocked. Instead of showing a broken overlay or forcing you to click through dialogs, it will **automatically fall back to the system's native region tool** (Portal). This ensures you can always take a screenshot without complex workarounds.

If you prefer the native tool, you can enable **"Use modern capture"** to skip the check entirely.
