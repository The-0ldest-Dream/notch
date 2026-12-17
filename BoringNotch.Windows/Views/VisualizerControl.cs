using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace BoringNotch;

/// <summary>
/// The little animated equaliser bars (MusicVisualizer.swift). Like the original,
/// the motion is decorative rather than driven by the real audio signal.
/// </summary>
public sealed class VisualizerControl : FrameworkElement
{
    public static readonly DependencyProperty IsActiveProperty = DependencyProperty.Register(
        nameof(IsActive), typeof(bool), typeof(VisualizerControl),
        new PropertyMetadata(false, (d, _) => ((VisualizerControl)d).UpdateTimer()));

    public static readonly DependencyProperty BarColorProperty = DependencyProperty.Register(
        nameof(BarColor), typeof(Color), typeof(VisualizerControl),
        new FrameworkPropertyMetadata(Colors.White, FrameworkPropertyMetadataOptions.AffectsRender));

    public bool IsActive { get => (bool)GetValue(IsActiveProperty); set => SetValue(IsActiveProperty, value); }
    public Color BarColor { get => (Color)GetValue(BarColorProperty); set => SetValue(BarColorProperty, value); }

    private const int Bars = 5;
    private readonly double[] _levels = new double[Bars];
    private readonly double[] _targets = new double[Bars];
    private readonly Random _rng = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private int _frame;

    public VisualizerControl()
    {
        for (int i = 0; i < Bars; i++) _levels[i] = _targets[i] = 0.15;
        _timer.Tick += (_, _) => Step();
        IsVisibleChanged += (_, _) => UpdateTimer();
        Unloaded += (_, _) => _timer.Stop();
        Loaded += (_, _) => UpdateTimer();
    }

    private void UpdateTimer()
    {
        bool run = IsActive && IsVisible;
        if (run && !_timer.IsEnabled) _timer.Start();
        else if (!run && _timer.IsEnabled) { _timer.Stop(); }
        if (!run) { for (int i = 0; i < Bars; i++) _targets[i] = 0.15; Step(); }
    }

    private void Step()
    {
        _frame++;
        bool changed = false;
        for (int i = 0; i < Bars; i++)
        {
            if (IsActive && _frame % 3 == 0)
                _targets[i] = 0.25 + _rng.NextDouble() * 0.75;

            double next = _levels[i] + (_targets[i] - _levels[i]) * 0.35;
            if (Math.Abs(next - _levels[i]) > 0.001) changed = true;
            _levels[i] = next;
        }
        if (changed || IsActive) InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;

        double gap = Math.Max(1, w * 0.08);
        double barW = (w - gap * (Bars - 1)) / Bars;
        var brush = new SolidColorBrush(BarColor);
        brush.Freeze();

        for (int i = 0; i < Bars; i++)
        {
            double bh = Math.Max(2, h * _levels[i]);
            double x = i * (barW + gap);
            double y = (h - bh) / 2;
            dc.DrawRoundedRectangle(brush, null, new Rect(x, y, barW, bh), barW / 2, barW / 2);
        }
    }
}
