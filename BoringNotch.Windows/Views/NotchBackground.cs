using System;
using System.Windows;
using System.Windows.Media;

namespace BoringNotch;

internal static class NotchGeometry
{
    /// <summary>
    /// Port of NotchShape.swift: a black slab with concave (inward) top corners that
    /// blend into the top of the screen and convex rounded bottom corners.
    /// </summary>
    public static StreamGeometry Create(double w, double h, double top, double bottom)
    {
        top = Math.Max(0, Math.Min(top, w / 2));
        bottom = Math.Max(0, Math.Min(bottom, Math.Max(0, h - top)));
        bottom = Math.Min(bottom, Math.Max(0, (w - 2 * top) / 2));

        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(0, 0), true, true);
            c.QuadraticBezierTo(new Point(top, 0), new Point(top, top), true, false);
            c.LineTo(new Point(top, h - bottom), true, false);
            c.QuadraticBezierTo(new Point(top, h), new Point(top + bottom, h), true, false);
            c.LineTo(new Point(w - top - bottom, h), true, false);
            c.QuadraticBezierTo(new Point(w - top, h), new Point(w - top, h - bottom), true, false);
            c.LineTo(new Point(w - top, top), true, false);
            c.QuadraticBezierTo(new Point(w - top, 0), new Point(w, 0), true, false);
        }
        g.Freeze();
        return g;
    }
}

/// <summary>Draws the animated notch silhouette. Radii are dependency properties so they can be animated.</summary>
public sealed class NotchBackground : FrameworkElement
{
    public static readonly DependencyProperty TopRadiusProperty = DependencyProperty.Register(
        nameof(TopRadius), typeof(double), typeof(NotchBackground),
        new FrameworkPropertyMetadata(6.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty BottomRadiusProperty = DependencyProperty.Register(
        nameof(BottomRadius), typeof(double), typeof(NotchBackground),
        new FrameworkPropertyMetadata(14.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public double TopRadius
    {
        get => (double)GetValue(TopRadiusProperty);
        set => SetValue(TopRadiusProperty, value);
    }

    public double BottomRadius
    {
        get => (double)GetValue(BottomRadiusProperty);
        set => SetValue(BottomRadiusProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        dc.DrawGeometry(Brushes.Black, null, NotchGeometry.Create(w, h, TopRadius, BottomRadius));
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        InvalidateVisual();
    }
}
