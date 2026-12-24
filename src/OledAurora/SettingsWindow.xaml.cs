using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using OledAurora.Core;

namespace OledAurora;

public partial class SettingsWindow : Window
{
    private readonly App _app;
    private readonly DispatcherTimer _previewTimer = new() { Interval = TimeSpan.FromSeconds(1.0 / 30) };
    private readonly Stopwatch _previewClock = new();
    private bool _loading = true;
    internal bool AllowClose { get; set; }

    public SettingsWindow(App app)
    {
        _app = app;
        InitializeComponent();
        var version = typeof(App).Assembly.GetName().Version!;
        VersionLabel.Text = $"FO48U · {version.Major}.{version.Minor}.{version.Build}";
        Height = Math.Min(860, SystemParameters.WorkArea.Height - 48);
        LoadSettings(app.Settings);
        _previewTimer.Tick += (_, _) => DrawMiniPreview();
        IsVisibleChanged += (_, _) => StartMiniPreview();
        StateChanged += (_, _) => StartMiniPreview();
        app.StatusChanged += RefreshStatus;
        Closing += OnClosing;
        Closed += (_, _) => app.StatusChanged -= RefreshStatus;
        RefreshStatus();
    }

    internal void RefreshMonitors()
    {
        var selected = MonitorBox.SelectedValue as string ?? _app.Settings.MonitorDeviceName;
        var choices = MonitorService.Choices();
        MonitorBox.ItemsSource = choices;
        MonitorBox.SelectedValue = choices.Any(x => x.DeviceName == selected) ? selected : "";
    }

    private void LoadSettings(AppSettings settings)
    {
        _loading = true;
        MonitorBox.ItemsSource = MonitorService.Choices();
        MonitorBox.SelectedValue = settings.MonitorDeviceName;
        if (MonitorBox.SelectedIndex < 0) MonitorBox.SelectedIndex = 0;
        CoverageSlider.Value = settings.CoveragePercent;
        OpacitySlider.Value = settings.OpacityPercent;
        DurationSlider.Value = settings.DurationSeconds;
        IntervalSlider.Value = settings.IntervalSeconds;
        PaletteBox.SelectedIndex = (int)settings.Palette;
        RendererBox.SelectedIndex = (int)settings.NorthernLightsRenderer;
        FpsBox.SelectedIndex = settings.FramesPerSecond == 60 ? 1 : 0;
        EnabledBox.IsChecked = settings.Enabled;
        FullscreenBox.IsChecked = settings.PauseOnFullscreen;
        StartupBox.IsChecked = settings.StartWithWindows;
        _loading = false;
        UpdatePreview();
    }

    private AppSettings ReadSettings() => new AppSettings
    {
        Enabled = EnabledBox.IsChecked == true,
        MonitorDeviceName = MonitorBox.SelectedValue as string ?? "",
        CoveragePercent = CoverageSlider.Value,
        OpacityPercent = OpacitySlider.Value,
        DurationSeconds = DurationSlider.Value,
        IntervalSeconds = (int)IntervalSlider.Value,
        FramesPerSecond = FpsBox.SelectedIndex == 1 ? 60 : 30,
        Palette = SelectedPalette,
        NorthernLightsRenderer = SelectedRenderer,
        PauseOnFullscreen = FullscreenBox.IsChecked == true,
        StartWithWindows = StartupBox.IsChecked == true
    }.Normalize();

    private void UpdatePreview()
    {
        if (_loading) return;
        CoverageLabel.Text = $"{CoverageSlider.Value:0}%";
        OpacityLabel.Text = $"{OpacitySlider.Value:0}%";
        DurationLabel.Text = $"{DurationSlider.Value:0} с";
        IntervalLabel.Text = $"{IntervalSlider.Value / 60:0.##} мин · {IntervalSlider.Value:0} с";
        RendererPanel.Visibility = SelectedPalette == WavePalette.NorthernLights ? Visibility.Visible : Visibility.Collapsed;
        bool shader = OverlayShaderEffect.UsesShader(SelectedPalette, SelectedRenderer);
        bool fallback = shader && !OverlayShaderEffect.IsSupported;
        RendererHint.Visibility = fallback ? Visibility.Visible : Visibility.Collapsed;
        RendererHint.Text = SelectedPalette == WavePalette.NorthernLights
            ? "GPU недоступен в этом сеансе. Включено классическое северное сияние."
            : "GPU недоступен в этом сеансе. Вместо шейдера будут показаны мягкие волны в цветах эффекта.";
        PreviewCaption.Text = SelectedPalette switch
        {
            WavePalette.NorthernLights when shader => "Изумрудные лучи и фиолетовые переливы",
            WavePalette.NorthernLights => "Мягкие складки полярного сияния",
            WavePalette.TidalGlass => "Солнечные блики и лучи под водой",
            WavePalette.StarDrift => "Звёздная пыль в облаках туманности",
            WavePalette.SolarSilk => "Золотые нити на складках шёлка",
            WavePalette.Smoke => "Серебристая дымка",
            _ => "Мягкие переливы холодных оттенков"
        };
        DrawMiniPreview();
    }

    // Play both transitions once, then leave the preview clear until replay.
    private void StartMiniPreview()
    {
        if (!IsVisible || WindowState == WindowState.Minimized)
        {
            StopMiniPreview();
            return;
        }
        MiniPreview.BeginPass();
        _previewClock.Restart();
        DrawMiniPreview();
        _previewTimer.Start();
    }

    private void StopMiniPreview()
    {
        _previewTimer.Stop();
        _previewClock.Stop();
    }

    private void DrawMiniPreview()
    {
        double seconds = _previewClock.Elapsed.TotalSeconds;
        double duration = DurationSlider.Value;
        // A later duration change must not bring a finished effect back into view.
        if (!_previewClock.IsRunning && seconds > 0) seconds = duration;
        MiniPreview.SetFrame(seconds, OpacitySlider.Value / 100, SelectedPalette, SelectedRenderer,
            AnimationMath.EntranceProgress(seconds, duration), AnimationMath.ExitProgress(seconds, duration));
        if (seconds >= duration) StopMiniPreview();
    }

    private WavePalette SelectedPalette => PaletteBox.SelectedIndex >= 0
        && Enum.IsDefined((WavePalette)PaletteBox.SelectedIndex) ? (WavePalette)PaletteBox.SelectedIndex : WavePalette.Aurora;
    private NorthernLightsRenderer SelectedRenderer => RendererBox.SelectedIndex == 1
        ? NorthernLightsRenderer.Shader : NorthernLightsRenderer.Classic;

    private void ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e) => UpdatePreview();
    private void PaletteChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        UpdatePreview();
        StartMiniPreview();
    }
    private void ReplayMiniPreview(object sender, RoutedEventArgs e) => StartMiniPreview();
    private void PreviewClick(object sender, RoutedEventArgs e) => _app.PlayPreview(ReadSettings());

    private void SaveClick(object sender, RoutedEventArgs e)
    {
        if (_app.ApplySettings(ReadSettings())) Hide();
    }

    internal void SetEnabledIndicator(bool enabled) => EnabledBox.IsChecked = enabled;

    private void RefreshStatus()
    {
        StatusLabel.Text = _app.Status;
        WarningLabel.Text = _app.Warning;
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (!AllowClose) { e.Cancel = true; Hide(); }
    }
}
