using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OledAurora.Core;

namespace OledAurora;

internal static class VisualChecks
{
    // Inspect actual WPF output, including alpha after compositing the opacity mask.
    // No desktop capture or visible window is needed.
    internal static int Run(string reportPath)
    {
        var results = new List<object>();
        var directory = Path.GetDirectoryName(Path.GetFullPath(reportPath))!;
        Directory.CreateDirectory(directory);
        try
        {
            var sizes = new[]
            {
                (Width: 960, Height: 27, Scale: 1.0),   // 5% at a small preview scale
                (Width: 960, Height: 108, Scale: 1.0),  // 20%
                (Width: 960, Height: 216, Scale: 1.0),  // 40%
                (Width: 1920, Height: 216, Scale: 1.5),
                (Width: 3840, Height: 864, Scale: 2.0)
            };
            // Check packaging even on a CI machine without GPU support.
            var shaders = new Dictionary<WavePalette, byte[]>();
            foreach (var palette in Enum.GetValues<WavePalette>())
            {
                bool shaderOnly = palette is WavePalette.TidalGlass or WavePalette.StarDrift or WavePalette.SolarSilk;
                bool hasShader = shaderOnly || palette == WavePalette.NorthernLights;
                Check(OverlayShaderEffect.UsesShader(palette, NorthernLightsRenderer.Shader) == hasShader
                    && OverlayShaderEffect.UsesShader(palette, NorthernLightsRenderer.Classic) == shaderOnly,
                    $"{palette} respects the scope of the northern lights renderer setting");
                if (!hasShader) continue;
                using var stream = Application.GetResourceStream(OverlayShaderEffect.ResourceUri(palette))!.Stream;
                var bytecode = new byte[checked((int)stream.Length)];
                stream.ReadExactly(bytecode);
                Check(BitConverter.ToUInt32(bytecode) == 0xffff0300 && !shaders.Values.Any(other => other.SequenceEqual(bytecode)),
                    $"{palette} has distinct embedded ps_3_0 bytecode");
                shaders.Add(palette, bytecode);
            }

            // RenderTargetBitmap cannot execute PS 3.0. Explicitly exercise the
            // application fallback for every shader, even on a GPU-equipped PC.
            var previousMode = RenderOptions.ProcessRenderMode;
            try
            {
                RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
                foreach (var palette in Enum.GetValues<WavePalette>())
                    CheckFrames(palette, NorthernLightsRenderer.Classic);
                CheckFrames(WavePalette.NorthernLights, NorthernLightsRenderer.Shader);
            }
            finally { RenderOptions.ProcessRenderMode = previousMode; }

            bool shaderSupported = OverlayShaderEffect.IsSupported;
            results.Add(new { check = "PS 3.0 GPU frame checks", skipped = !shaderSupported,
                reason = shaderSupported ? null : "No WPF PS 3.0 hardware support in this session" });
            if (shaderSupported)
            {
                foreach (var (palette, bytecode) in shaders)
                {
                    using var gpu = new ShaderFrameRenderer(bytecode);
                    CheckFrames(palette, NorthernLightsRenderer.Shader, gpu);
                    CheckVariations(palette, gpu);
                    CheckEntrance(palette, gpu);
                }
            }

            void CheckEntrance(WavePalette palette, ShaderFrameRenderer gpu)
            {
                const int width = 960, height = 108;
                string label = $"{palette} GPU entrance";
                var start = Pixels(gpu.Render(width, height, 0, entrance: 0));
                Check(start.All(value => value == 0), label + " starts transparent before masking");

                // Freeze the scene so only the reveal progresses between samples.
                BitmapSource At(double p) => gpu.Render(width, height, .5, entrance: p);
                double progress = palette == WavePalette.SolarSilk ? .30 : .35;
                var raw = At(progress);
                Check(IsPremultiplied(Pixels(raw)), label + " preserves premultiplied transparency");
                var partial = Pixels(MaskShaderFrame(raw, 1));
                Check(MaxAlpha(partial, width, (int)Math.Ceiling(height * .96), height) == 0,
                    label + " keeps the bottom transparent");
                var full = CheckViewport(MaskShaderFrame(At(1), 1), label + " at completion");
                byte[] Masked(double p) => Pixels(MaskShaderFrame(At(p), 1));
                double limit = .2 * Difference(start, full);
                double step = Difference(partial, Masked(progress + .02));
                Check(Difference(start, Masked(.02)) < limit && step > 0 && step < limit && Difference(Masked(.98), full) < limit,
                    label + " advances smoothly from start to finish");

                // Compare alpha in a 6 × 4 grid after factoring out global brightness.
                static double[] Tiles(byte[] frame)
                {
                    var tiles = new double[6 * 4];
                    for (int y = 0; y < height; y++)
                        for (int x = 0; x < width; x++)
                            tiles[(x * 6 / width) * 4 + y * 4 / height] += frame[(y * width + x) * 4 + 3];
                    return tiles;
                }
                var early = Tiles(partial);
                var complete = Tiles(full);
                double fraction = early.Sum() / complete.Sum();
                double residual = early.Zip(complete, (a, b) => Math.Abs(a - fraction * b)).Sum();
                Check(fraction is > .001 and < .99 && residual > .1 * early.Sum(), label + " reveals distinct regions");
                if (palette == WavePalette.SolarSilk)
                    Check(Math.Min(early[..4].Sum(), early[^4..].Sum()) > early[8..16].Sum(),
                        label + " has threads at both edges before reaching the center");
            }

            void CheckVariations(WavePalette palette, ShaderFrameRenderer gpu)
            {
                const int width = 960, height = 108;
                const double time = 2.4;
                var samples = new List<byte[]> { Pixels(MaskShaderFrame(gpu.Render(width, height, time), 1)) };
                foreach (var variation in new[] { new Point(-1, .6), new Point(.75, -1) })
                {
                    string label = $"{palette} GPU variation x={variation.X} y={variation.Y}";
                    var raw = gpu.Render(width, height, time, variation);
                    var pixels = Pixels(raw);
                    Check(IsPremultiplied(pixels), label + " has valid premultiplied transparency");
                    var frame = CheckViewport(MaskShaderFrame(raw, 1), label);
                    double separation = samples.Min(other => Difference(frame, other));
                    Check(separation > .5, $"{label} differs from previous samples (minimum delta {separation:F2})");
                    var next = gpu.Render(width, height, time + 1.0 / 30, variation);
                    double step = Difference(frame, Pixels(MaskShaderFrame(next, 1)));
                    Check(step > 0 && step < separation * .5, $"{label} changes smoothly over one frame (delta {step:F2})");
                    Check(pixels.SequenceEqual(Pixels(gpu.Render(width, height, time, variation))),
                        label + " repeats exactly at the same time");
                    samples.Add(frame);
                }
            }

            byte[] CheckViewport(BitmapSource bitmap, string label)
            {
                int width = bitmap.PixelWidth, height = bitmap.PixelHeight;
                var pixels = Pixels(bitmap);
                Check(CoversWidth(pixels, width, height), label + " is visible across the width");
                Check(MaxAlpha(pixels, width, (int)Math.Ceiling(height * .96), height) == 0,
                    label + " has a transparent bottom margin");
                Check(MaxAlpha(pixels, width, (int)Math.Ceiling(height * .8), height) <= 24,
                    label + " fades before the bottom margin");
                return pixels;
            }

            void CheckFrames(WavePalette palette, NorthernLightsRenderer renderer, ShaderFrameRenderer? gpu = null)
            {
                // Reuse the visual to verify mask updates after a range/DPI change.
                var visual = new AuroraVisual();
                bool fallback = gpu is null && OverlayShaderEffect.UsesShader(palette, renderer);
                string mode = gpu is not null ? "GPU" : fallback ? "fallback" : "classic";
                foreach (var size in sizes)
                {
                    byte[]? firstFrame = null;
                    foreach (double time in new[] { 0.0, 2.4, 6.0, 15.0 })
                    {
                        string label = $"{palette} {mode} {size.Width}x{size.Height} @{size.Scale:0.0} t={time:0.0}";
                        BitmapSource bitmap;
                        if (gpu is null)
                        {
                            bitmap = Render(visual, size.Width, size.Height, size.Scale, time, palette, renderer);
                            Check(!visual.IsUsingShader, label + " uses software rendering");
                        }
                        else
                        {
                            var raw = gpu.Render(size.Width, size.Height, time);
                            Check(IsPremultiplied(Pixels(raw)), label + " has valid premultiplied transparency");
                            bitmap = MaskShaderFrame(raw, size.Scale);
                        }
                        var pixels = CheckViewport(bitmap, label);
                        if (firstFrame is null) firstFrame = pixels;
                        else Check(Difference(firstFrame, pixels) > .1, label + " moves across time");
                        if (gpu is null && !fallback && size.Width == 960 && size.Height == 108 && time == 2.4)
                            SavePng(bitmap, Path.Combine(directory, $"animation-{palette}.png"));
                    }
                }
                if (fallback || (gpu is null && palette != WavePalette.NorthernLights)) return;
                string prefix = gpu is null ? "northern-lights"
                    : "shader-" + JsonNamingPolicy.KebabCaseLower.ConvertName(palette.ToString());
                for (int i = 0; i < 12; i++)
                {
                    double time = i * .5;
                    var frame = gpu is null ? Render(visual, 960, 192, 1, time, palette)
                        : MaskShaderFrame(gpu.Render(960, 192, time, entrance: AnimationMath.EntranceProgress(time, 6)),
                            1, .8 * AnimationMath.Envelope(time, 6, shaderEntrance: true));
                    SavePng(frame, Path.Combine(directory, $"{prefix}-{i:00}.png"));
                }
            }
            WriteReport(true, null);
            return 0;
        }
        catch (Exception ex) { WriteReport(false, ex.ToString()); return 1; }

        void Check(bool value, string label)
        {
            results.Add(new { check = label, passed = value });
            if (!value) throw new InvalidOperationException(label);
        }
        void WriteReport(bool passed, string? error) => File.WriteAllText(reportPath,
            JsonSerializer.Serialize(new { passed, checks = results, error }, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static RenderTargetBitmap Render(AuroraVisual visual, int width, int height, double scale, double seconds, WavePalette palette,
        NorthernLightsRenderer renderer = NorthernLightsRenderer.Classic)
    {
        // A clipped parent reproduces the layered window's hard rectangular limit.
        var parent = new Grid { Width = width / scale, Height = height / scale, ClipToBounds = true };
        if (visual.Parent is Panel previous) previous.Children.Remove(visual);
        parent.Children.Add(visual);
        visual.SetFrame(seconds, .8, palette, renderer);
        parent.Measure(new Size(parent.Width, parent.Height));
        parent.Arrange(new Rect(0, 0, parent.Width, parent.Height));
        parent.UpdateLayout();
        var bitmap = new RenderTargetBitmap(width, height, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(parent);
        return bitmap;
    }

    private static byte[] Pixels(BitmapSource bitmap)
    {
        var pixels = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4];
        bitmap.CopyPixels(pixels, bitmap.PixelWidth * 4, 0);
        return pixels;
    }

    private static RenderTargetBitmap MaskShaderFrame(BitmapSource frame, double scale, double opacity = .8)
    {
        // Read back actual GPU output, then composite the same WPF mask used by
        // AuroraVisual. This validates both stages without pretending that WPF's
        // software bitmap renderer can execute PS 3.0.
        var size = new Size(frame.PixelWidth / scale, frame.PixelHeight / scale);
        var viewport = new AuroraVisual();
        viewport.Measure(size);
        viewport.Arrange(new Rect(size));
        viewport.UpdateLayout(); // OnRenderSizeChanged installs the viewport mask after Arrange.
        if (viewport.OpacityMask is null) throw new InvalidOperationException("Missing overlay opacity mask.");
        var image = new Image { Source = frame, Width = size.Width, Height = size.Height,
            Stretch = Stretch.Fill, Opacity = opacity, OpacityMask = viewport.OpacityMask };
        image.Measure(size);
        image.Arrange(new Rect(size));
        var bitmap = new RenderTargetBitmap(frame.PixelWidth, frame.PixelHeight, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(image);
        return bitmap;
    }

    private static bool IsPremultiplied(byte[] pixels)
    {
        for (int i = 0; i < pixels.Length; i += 4)
            if (pixels[i] > pixels[i + 3] || pixels[i + 1] > pixels[i + 3] || pixels[i + 2] > pixels[i + 3])
                return false;
        return true;
    }

    private static bool CoversWidth(byte[] pixels, int width, int height)
    {
        // A single bright patch should not pass as a monitor-wide overlay.
        const int strips = 8;
        for (int strip = 0; strip < strips; strip++)
        {
            int left = width * strip / strips, right = width * (strip + 1) / strips;
            int visible = 0;
            for (int y = 0; y < height * .7; y++)
                for (int x = left; x < right; x++)
                    if (pixels[(y * width + x) * 4 + 3] > 10) visible++;
            if (visible < (right - left) * height * .01) return false;
        }
        return true;
    }

    private static byte MaxAlpha(byte[] pixels, int width, int startY, int endY)
    {
        byte max = 0;
        for (int i = startY * width * 4 + 3; i < endY * width * 4; i += 4)
            if (pixels[i] > max) max = pixels[i];
        return max;
    }

    private static double Difference(byte[] first, byte[] second)
    {
        long difference = 0;
        for (int i = 0; i < first.Length; i++) difference += Math.Abs(first[i] - second[i]);
        return (double)difference / first.Length;
    }

    internal static void SavePng(BitmapSource bitmap, string path)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }
}
