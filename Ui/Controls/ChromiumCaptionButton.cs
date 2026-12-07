using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace _1RM.Controls;

// Geometry and state rules follow Chromium windows_caption_button / windows_icon_painter.
// Chromium copyright and BSD license: third_party/chromium-caption-LICENSE.txt.
public enum ChromiumCaptionGlyph { Minimize, Maximize, Close, FullScreen, Menu }

public sealed class ChromiumCaptionButton : Button
{
    public static readonly DependencyProperty GlyphProperty = DependencyProperty.Register(
        nameof(Glyph), typeof(ChromiumCaptionGlyph), typeof(ChromiumCaptionButton),
        new FrameworkPropertyMetadata(ChromiumCaptionGlyph.Minimize, FrameworkPropertyMetadataOptions.AffectsRender));
    public ChromiumCaptionGlyph Glyph { get => (ChromiumCaptionGlyph)GetValue(GlyphProperty); set => SetValue(GlyphProperty, value); }
    private Window? _window;
    private bool _nativeHover, _nativePressed;
    internal void SetNativeState(bool hover, bool pressed) { _nativeHover = hover; _nativePressed = pressed; InvalidateVisual(); }

    public ChromiumCaptionButton()
    {
        Width = 46; Height = 40; Padding = new Thickness(0); BorderThickness = new Thickness(0);
        Focusable = true;
        Template = new ControlTemplate(typeof(Button)) { VisualTree = new FrameworkElementFactory(typeof(Grid)) };
        SetResourceReference(ForegroundProperty, "ChromiumCaptionForegroundBrush");
        SetResourceReference(FocusVisualStyleProperty, "ChromiumKeyboardFocusStyle");
        Loaded += (_, _) =>
        {
            _window = Window.GetWindow(this);
            if (_window == null) return;
            _window.Activated += Refresh; _window.Deactivated += Refresh; _window.StateChanged += Refresh;
        };
        Unloaded += (_, _) =>
        {
            if (_window == null) return;
            _window.Activated -= Refresh; _window.Deactivated -= Refresh; _window.StateChanged -= Refresh;
            _window = null;
        };
    }
    private void Refresh(object? sender, EventArgs e) { _nativeHover = _nativePressed = false; InvalidateVisual(); }
    protected override void OnMouseEnter(MouseEventArgs e) { base.OnMouseEnter(e); InvalidateVisual(); }
    protected override void OnMouseLeave(MouseEventArgs e) { base.OnMouseLeave(e); InvalidateVisual(); }
    protected override void OnIsPressedChanged(DependencyPropertyChangedEventArgs e) { base.OnIsPressedChanged(e); InvalidateVisual(); }
    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == IsEnabledProperty || e.Property == ForegroundProperty) InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        bool hover = IsEnabled && (IsMouseOver || _nativeHover), pressed = IsEnabled && (IsPressed || _nativePressed);
        var foreground = (Foreground as SolidColorBrush)?.Color ?? Colors.Black;
        bool whiteClose = Glyph == ChromiumCaptionGlyph.Close && (hover || pressed);
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        if (hover || pressed)
            dc.DrawRectangle(new SolidColorBrush(Glyph == ChromiumCaptionGlyph.Close
                ? Color.FromArgb(pressed ? (byte)0x98 : (byte)0xFF, 0xE8, 0x11, 0x23)
                : Color.FromArgb(pressed ? (byte)0x33 : (byte)0x1A, foreground.R, foreground.G, foreground.B)), null, new Rect(RenderSize));
        if (whiteClose) foreground = Colors.White;
        else if (_window?.IsActive == false || !IsEnabled) foreground.A = 0x66;
        var brush = new SolidColorBrush(foreground);
        var dpi = VisualTreeHelper.GetDpi(this);
        double s = dpi.DpiScaleX;
        double Round(double value) => Math.Round(value, MidpointRounding.AwayFromZero);
        double size = Round(10 * s), stroke = Math.Max(1, Round(s));
        double x = Math.Floor((ActualWidth * s - size) / 2), y = Math.Floor((ActualHeight * dpi.DpiScaleY - size) / 2);
        dc.PushTransform(new ScaleTransform(1 / s, 1 / dpi.DpiScaleY));
        var pen = new Pen(brush, stroke);
        if (Glyph == ChromiumCaptionGlyph.Minimize)
        {
            double cy = y + Math.Floor(size / 2);
            var guide = new GuidelineSet(); guide.GuidelinesY.Add(cy - stroke / 2); guide.GuidelinesY.Add(cy + stroke / 2);
            dc.PushGuidelineSet(guide); dc.DrawLine(pen, new Point(x, cy), new Point(x + size, cy)); dc.Pop();
        }
        else if (Glyph == ChromiumCaptionGlyph.Maximize)
        {
            double inset = stroke / 2, radius = Math.Floor(1.5 * s);
            if (_window?.WindowState == WindowState.Maximized)
            {
                double offset = Math.Max(2, Round(2 * s));
                var rear = new Rect(x + offset + inset, y + inset, size - offset - stroke, size - offset - stroke);
                var front = new Rect(x + inset, y + offset + inset, size - offset - stroke, size - offset - stroke);
                var clip = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new Rect(x, y, size, size)), new RectangleGeometry(new Rect(x, y + offset - stroke, size - offset + stroke, size)));
                dc.PushClip(clip); dc.DrawRoundedRectangle(null, pen, rear, radius, radius); dc.Pop();
                dc.DrawRoundedRectangle(null, pen, front, radius, radius);
            }
            else dc.DrawRoundedRectangle(null, pen, new Rect(x + inset, y + inset, size - stroke, size - stroke), radius, radius);
        }
        else if (Glyph == ChromiumCaptionGlyph.Close)
        {
            dc.PushClip(new RectangleGeometry(new Rect(x, y, size, size)));
            var cross = new Pen(brush, stroke * (whiteClose ? 1.10 : 1.05));
            dc.DrawLine(cross, new Point(x, y), new Point(x + size, y + size));
            dc.DrawLine(cross, new Point(x + size, y), new Point(x, y + size)); dc.Pop();
        }
        else if (Glyph == ChromiumCaptionGlyph.Menu)
        {
            for (int i = 0; i < 3; i++)
            {
                double cy = y + Round(i * size / 2) + stroke / 2;
                dc.DrawLine(pen, new Point(x, cy), new Point(x + size, cy));
            }
        }
        else
        {
            double a = stroke / 2, b = size - a, arm = Round(size * .4);
            dc.DrawLine(pen, new Point(x + a, y + b), new Point(x + b, y + a));
            dc.DrawLine(pen, new Point(x + a, y + b - arm), new Point(x + a, y + b));
            dc.DrawLine(pen, new Point(x + a, y + b), new Point(x + a + arm, y + b));
            dc.DrawLine(pen, new Point(x + b - arm, y + a), new Point(x + b, y + a));
            dc.DrawLine(pen, new Point(x + b, y + a), new Point(x + b, y + a + arm));
        }
        dc.Pop();
    }
}
