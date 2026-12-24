using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OledAurora.Core;

namespace OledAurora;

internal static class SmokeTest
{
    // Runs the actual WPF/Win32 overlay without loading or writing user preferences.
    internal static async Task<int> RunAsync(string reportPath)
    {
        var results = new List<object>();
        OverlayWindow? overlay = null;
        try
        {
            var screen = MonitorService.Resolve("");
            var settings = new AppSettings { DurationSeconds = 2, OpacityPercent = 5 };
            overlay = new OverlayWindow();
            overlay.Play(settings, screen);
            // The user may change applications while the test is running.
            // Assert that the overlay never takes focus, rather than freezing their foreground window.
            bool focusStayedOutsideOverlay = NativeMethods.GetForegroundWindow() != overlay.Handle;
            await Task.Delay(450);
            var styles = NativeMethods.GetWindowLongPtr(overlay.Handle, NativeMethods.GwlExStyle).ToInt64();
            Check((styles & (NativeMethods.ExLayered | NativeMethods.ExTransparent | NativeMethods.ExNoActivate | NativeMethods.ExToolWindow))
                == (NativeMethods.ExLayered | NativeMethods.ExTransparent | NativeMethods.ExNoActivate | NativeMethods.ExToolWindow), "Layered + click-through + no-activate + tool-window styles");
            Check(focusStayedOutsideOverlay && NativeMethods.GetForegroundWindow() != overlay.Handle, "Overlay does not receive foreground focus");
            Check(NativeMethods.GetWindowRect(overlay.Handle, out var rect), "Native window bounds available");
            Check(rect.Left == screen.Bounds.Left && rect.Top == screen.Bounds.Top && rect.Right - rect.Left == screen.Bounds.Width
                && rect.Bottom - rect.Top == AnimationMath.CoverageHeight(screen.Bounds.Height, 20), "Physical monitor bounds and 20% height");
            Check(overlay.RenderedFrames > 0, "WPF animation rendered frames");
            Check(NativeMethods.IsWindowVisible(overlay.Handle), "Overlay visible during playback");
            await Task.Delay(1900);
            Check(!overlay.IsPlaying && !NativeMethods.IsWindowVisible(overlay.Handle), "Overlay hidden after duration");
            int stoppedFrames = overlay.RenderedFrames;
            await Task.Delay(200);
            Check(overlay.RenderedFrames == stoppedFrames, "Rendering stopped between cycles");
            overlay.Play(settings with { CoveragePercent = 35, Palette = WavePalette.Smoke }, screen);
            await Task.Delay(150);
            NativeMethods.GetWindowRect(overlay.Handle, out rect);
            Check(rect.Bottom - rect.Top == AnimationMath.CoverageHeight(screen.Bounds.Height, 35), "Replay and changed coverage");
            overlay.Stop();
            var surface = ((AuroraVisual)overlay.Content).Children[0];
            foreach (var palette in Enum.GetValues<WavePalette>())
            {
                if (!OverlayShaderEffect.UsesShader(palette, NorthernLightsRenderer.Shader)) continue;
                // Shader-only effects must work even when classic northern lights is selected.
                var renderer = palette == WavePalette.NorthernLights ? NorthernLightsRenderer.Shader : NorthernLightsRenderer.Classic;
                var selection = settings with { Palette = palette, NorthernLightsRenderer = renderer };
                overlay.Play(selection, screen);
                var initialPattern = (surface.Effect as OverlayShaderEffect)?.Variation;
                await Task.Delay(250);
                Check(overlay.RenderedFrames > 0 && overlay.IsUsingShader == OverlayShaderEffect.IsSupported,
                    $"{palette} uses GPU when supported and classic fallback otherwise");
                if (initialPattern is Point pattern)
                {
                    Check(surface.Effect is OverlayShaderEffect { Entrance: > 0 and <= 1 },
                        $"{palette} advances its entrance during playback");
                    Check((surface.Effect as OverlayShaderEffect)?.Variation == pattern,
                        $"{palette} keeps its pattern across frames");
                    if (palette == WavePalette.SolarSilk)
                    {
                        for (int i = 0; i < 50 && overlay.IsPlaying && surface.Effect is OverlayShaderEffect { Exit: 0 }; i++)
                            await Task.Delay(40);
                        Check(surface.Effect is OverlayShaderEffect { Entrance: 1, Exit: > 0 and < 1 },
                            "Overlay advances the exit after its entrance finishes");
                    }
                    overlay.Play(selection, screen);
                    Check(surface.Effect is OverlayShaderEffect { Entrance: 0, Exit: 0 },
                        $"{palette} resets both transitions on replay");
                    Check(surface.Effect is OverlayShaderEffect replay && replay.Variation != pattern,
                        $"{palette} picks a fresh pattern on replay");
                }
                overlay.Stop();
            }
            overlay.Play(settings with { Palette = WavePalette.NorthernLights }, screen);
            await Task.Delay(150);
            Check(!overlay.IsUsingShader && overlay.RenderedFrames > 0, "Switching back to classic northern lights works");
            overlay.Stop();
            Check(!overlay.IsPlaying, "Explicit stop");
            overlay.Play(settings with { CoveragePercent = 5, Palette = WavePalette.NorthernLights }, screen);
            await Task.Delay(150);
            NativeMethods.GetWindowRect(overlay.Handle, out rect);
            Check(overlay.RenderedFrames > 0 && rect.Bottom - rect.Top == AnimationMath.CoverageHeight(screen.Bounds.Height, 5),
                "Northern lights plays at minimum coverage");
            overlay.Stop();
            // Exercise the same registration path with F13/F14 while a user's older
            // copy may legitimately own the application's F10/F11 bindings.
            using (var hotkeys = new HotkeyService(() => { }, () => { }, 0x7C, 0x7D))
            {
                Check(hotkeys.Warning.Length == 0, "Global hotkeys registered and released");
            }
            using (var stream = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/aurora.ico"))!.Stream)
            using (var icon = new System.Drawing.Icon(stream))
            {
                Check(icon.Width > 0, "Embedded tray icon loads");
            }
            var window = new SettingsWindow((App)Application.Current) { AllowClose = true };
            var slider = (Slider)window.FindName("CoverageSlider");
            slider.Value = 35;
            Check(((TextBlock)window.FindName("CoverageLabel")).Text == "35%", "Settings controls update their displayed values");
            slider.Value = 20;
            var paletteBox = (ComboBox)window.FindName("PaletteBox");
            var preview = (AuroraVisual)window.FindName("MiniPreview");
            var rendererPanel = (FrameworkElement)window.FindName("RendererPanel");
            paletteBox.SelectedIndex = (int)WavePalette.NorthernLights;
            Check(((ComboBoxItem)paletteBox.SelectedItem).Content as string == "Северное сияние", "Northern lights can be selected in settings");
            var rendererBox = (ComboBox)window.FindName("RendererBox");
            rendererBox.SelectedIndex = 1;
            Check(rendererPanel.Visibility == Visibility.Visible && preview.IsUsingShader == OverlayShaderEffect.IsSupported,
                "Northern lights renderer selector controls the preview");
            foreach (var palette in Enum.GetValues<WavePalette>())
            {
                if (palette == WavePalette.NorthernLights) continue;
                paletteBox.SelectedIndex = (int)palette;
                bool shader = OverlayShaderEffect.UsesShader(palette, NorthernLightsRenderer.Shader);
                Check(paletteBox.SelectedIndex == (int)palette && rendererPanel.Visibility == Visibility.Collapsed && rendererBox.SelectedIndex == 1,
                    $"{palette} can be selected and preserves the hidden northern lights preference");
                Check(preview.IsUsingShader == (shader && OverlayShaderEffect.IsSupported), $"{palette} preview uses the expected renderer");
            }
            paletteBox.SelectedIndex = (int)WavePalette.NorthernLights;
            Check(preview.IsUsingShader == OverlayShaderEffect.IsSupported, "Returning to northern lights restores the shader preview");
            rendererBox.SelectedIndex = 0; // software screenshot cannot execute PS 3.0
            Check(!preview.IsUsingShader, "Classic northern lights preview switches the shader off");
            Check(((TextBlock)window.FindName("VersionLabel")).Text.EndsWith(typeof(App).Assembly.GetName().Version!.ToString(3), StringComparison.Ordinal),
                "Settings show the released version");
            var content = (FrameworkElement)window.Content;
            content.Measure(new Size(640, 820));
            content.Arrange(new Rect(0, 0, 640, 820));
            content.UpdateLayout();
            var bitmap = new RenderTargetBitmap(640, 820, 96, 96, PixelFormats.Pbgra32);
            var background = new DrawingVisual();
            using (var drawing = background.RenderOpen()) drawing.DrawRectangle(window.Background, null, new Rect(0, 0, 640, 820));
            bitmap.Render(background);
            bitmap.Render(content);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            var imagePath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(reportPath))!, "settings-preview.png");
            Directory.CreateDirectory(Path.GetDirectoryName(imagePath)!);
            using (var imageStream = File.Create(imagePath)) encoder.Save(imageStream);
            Check(content.ActualWidth > 0 && content.ActualHeight > 0, "Settings window lays out and renders");
            window.Close();
            WriteReport(true, null);
            return 0;
        }
        catch (Exception ex) { WriteReport(false, ex.ToString()); return 1; }
        finally { overlay?.Close(); }

        void Check(bool value, string label)
        {
            results.Add(new { check = label, passed = value });
            if (!value) throw new InvalidOperationException(label);
        }
        void WriteReport(bool passed, string? error)
        {
            var path = Path.GetFullPath(reportPath);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(new { passed, checks = results, error }, new JsonSerializerOptions { WriteIndented = true }));
        }
    }
}
