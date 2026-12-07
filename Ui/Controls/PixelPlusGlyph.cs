using System;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace _1RM.Controls;

// Use the caption buttons' 10 DIP geometry and physical-pixel stroke rounding.
public sealed class PixelPlusGlyph : FrameworkElement
{
    public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(
        typeof(PixelPlusGlyph), new FrameworkPropertyMetadata(Brushes.Black, FrameworkPropertyMetadataOptions.AffectsRender));
    public Brush Foreground { get => (Brush)GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        double Round(double value) => Math.Round(value, MidpointRounding.AwayFromZero);
        double width = Round(10 * dpi.DpiScaleX), height = Round(10 * dpi.DpiScaleY);
        double strokeX = Math.Max(1, Round(dpi.DpiScaleX)), strokeY = Math.Max(1, Round(dpi.DpiScaleY));
        double x = Math.Floor((ActualWidth * dpi.DpiScaleX - width) / 2);
        double y = Math.Floor((ActualHeight * dpi.DpiScaleY - height) / 2);
        double centerX = x + Round((width - strokeX) / 2) + strokeX / 2;
        double centerY = y + Round((height - strokeY) / 2) + strokeY / 2;
        drawingContext.PushTransform(new ScaleTransform(1 / dpi.DpiScaleX, 1 / dpi.DpiScaleY));
        drawingContext.DrawLine(new Pen(Foreground, strokeY), new Point(x, centerY), new Point(x + width, centerY));
        drawingContext.DrawLine(new Pen(Foreground, strokeX), new Point(centerX, y), new Point(centerX, y + height));
        drawingContext.Pop();
    }
}
