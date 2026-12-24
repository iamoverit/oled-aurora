using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using OledAurora.Core;

namespace OledAurora;

internal sealed class OverlayShaderEffect : ShaderEffect
{
    // PS 3.0 deliberately uses the GPU. WPF cannot execute it in its software renderer.
    internal static bool IsSupported => RenderOptions.ProcessRenderMode != System.Windows.Interop.RenderMode.SoftwareOnly
        && (RenderCapability.Tier >> 16) > 0 && RenderCapability.IsPixelShaderVersionSupported(3, 0);

    internal static bool UsesShader(WavePalette palette, NorthernLightsRenderer renderer) => palette switch
    {
        WavePalette.NorthernLights => renderer == NorthernLightsRenderer.Shader,
        WavePalette.TidalGlass or WavePalette.StarDrift or WavePalette.SolarSilk => true,
        _ => false
    };

    internal static Uri ResourceUri(WavePalette palette) =>
        new($"pack://application:,,,/OledAurora;component/Shaders/{palette}.ps");

    // Share frozen bytecode, but keep the preview's time and aspect independent of the overlay.
    private static readonly Dictionary<WavePalette, PixelShader> Shaders = new();
    public static readonly DependencyProperty TimeProperty = DependencyProperty.Register(nameof(Time), typeof(double),
        typeof(OverlayShaderEffect), new UIPropertyMetadata(0.0, PixelShaderConstantCallback(0)));
    public static readonly DependencyProperty AspectRatioProperty = DependencyProperty.Register(nameof(AspectRatio), typeof(double),
        typeof(OverlayShaderEffect), new UIPropertyMetadata(8.0, PixelShaderConstantCallback(1)));
    public static readonly DependencyProperty VariationProperty = DependencyProperty.Register(nameof(Variation), typeof(Point),
        typeof(OverlayShaderEffect), new UIPropertyMetadata(new Point(), PixelShaderConstantCallback(2)));
    public static readonly DependencyProperty EntranceProperty = DependencyProperty.Register(nameof(Entrance), typeof(double),
        typeof(OverlayShaderEffect), new UIPropertyMetadata(1.0, PixelShaderConstantCallback(3)));
    public static readonly DependencyProperty ExitProperty = DependencyProperty.Register(nameof(Exit), typeof(double),
        typeof(OverlayShaderEffect), new UIPropertyMetadata(0.0, PixelShaderConstantCallback(4)));

    internal static OverlayShaderEffect Create(WavePalette palette)
    {
        if (!Shaders.TryGetValue(palette, out var shader))
        {
            shader = new PixelShader { UriSource = ResourceUri(palette) };
            shader.Freeze();
            Shaders.Add(palette, shader);
        }
        var effect = new OverlayShaderEffect { PixelShader = shader };
        effect.UpdateShaderValue(TimeProperty);
        effect.UpdateShaderValue(AspectRatioProperty);
        effect.UpdateShaderValue(VariationProperty);
        effect.UpdateShaderValue(EntranceProperty);
        effect.UpdateShaderValue(ExitProperty);
        return effect;
    }

    public double Time { get => (double)GetValue(TimeProperty); set => SetValue(TimeProperty, value); }
    public double AspectRatio { get => (double)GetValue(AspectRatioProperty); set => SetValue(AspectRatioProperty, value); }
    public Point Variation { get => (Point)GetValue(VariationProperty); set => SetValue(VariationProperty, value); }
    public double Entrance { get => (double)GetValue(EntranceProperty); set => SetValue(EntranceProperty, value); }
    public double Exit { get => (double)GetValue(ExitProperty); set => SetValue(ExitProperty, value); }
}
