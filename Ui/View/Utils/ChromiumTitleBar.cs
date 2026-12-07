using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using _1RM.Controls;

namespace _1RM.View.Utils;

/// <summary>Custom pixels for the two tab/title windows; Win32 still owns window movement and Snap.</summary>
internal sealed class ChromiumTitleBar
{
    internal const double Height = 40, ButtonWidth = 46;
    private readonly Window _window;
    private readonly ChromiumCaptionButton _minimize, _maximize, _closeButton;
    private readonly Action _close;
    private HwndSource? _source;
    private bool _pressed;
    private IntPtr _handle;

    internal ChromiumTitleBar(Window window, ChromiumCaptionButton minimize, ChromiumCaptionButton maximize,
        ChromiumCaptionButton close, Action onClose)
    {
        _window = window; _minimize = minimize; _maximize = maximize; _closeButton = close; _close = onClose;
        minimize.Click += (_, _) => SystemCommands.MinimizeWindow(window);
        maximize.Click += (_, _) => ToggleMaximize();
        close.Click += (_, _) => _close();
        window.SourceInitialized += Initialize;
        window.Deactivated += (_, _) => Reset();
        window.StateChanged += (_, _) => UpdateState();
        window.DpiChanged += (_, _) => { Reset(); window.InvalidateVisual(); };
        window.Closed += (_, _) => _source?.RemoveHook(WndProc);
        UpdateState();
    }

    private void Initialize(object? sender, EventArgs e)
    {
        _handle = new WindowInteropHelper(_window).Handle;
        _source = HwndSource.FromHwnd(_handle);
        _source?.AddHook(WndProc);
        int rounded = 2;
        DwmSetWindowAttribute(_handle, 33, ref rounded, sizeof(int));
        SetWindowPos(_handle, IntPtr.Zero, 0, 0, 0, 0, 0x0020 | 0x0001 | 0x0002 | 0x0004 | 0x0010);
    }

    private void UpdateState()
    {
        bool resize = _window.ResizeMode is ResizeMode.CanResize or ResizeMode.CanResizeWithGrip;
        _maximize.IsEnabled = resize;
        _minimize.IsEnabled = _window.ResizeMode != ResizeMode.NoResize;
        _minimize.SetResourceReference(System.Windows.Automation.AutomationProperties.NameProperty, "Shell.Minimize");
        _maximize.SetResourceReference(System.Windows.Automation.AutomationProperties.NameProperty,
            _window.WindowState == WindowState.Maximized ? "Shell.Restore" : "Shell.Maximize");
        _closeButton.SetResourceReference(System.Windows.Automation.AutomationProperties.NameProperty, "Close");
        Reset();
    }
    private void ToggleMaximize()
    {
        UpdateState();
        if (!_maximize.IsEnabled) return;
        if (_window.WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(_window);
        else SystemCommands.MaximizeWindow(_window);
    }
    private void Reset() { _pressed = false; _maximize.SetNativeState(false, false); }
    private Point ClientPoint(IntPtr packed)
    {
        var p = new NativePoint { X = unchecked((short)(long)packed), Y = unchecked((short)((long)packed >> 16)) };
        ScreenToClient(_handle, ref p);
        var dpi = VisualTreeHelper.GetDpi(_window);
        return new Point(p.X / dpi.DpiScaleX, p.Y / dpi.DpiScaleY);
    }
    private bool InMaximize(Point point)
    {
        UpdateEnabled();
        return _maximize.IsEnabled && _maximize.IsVisible &&
            new Rect(_maximize.TranslatePoint(new Point(), (UIElement)_window.Content), _maximize.RenderSize).Contains(point);
    }
    private void UpdateEnabled()
    {
        _maximize.IsEnabled = _window.ResizeMode is ResizeMode.CanResize or ResizeMode.CanResizeWithGrip;
        _minimize.IsEnabled = _window.ResizeMode != ResizeMode.NoResize;
    }
    private bool IsCaption(Point point)
    {
        if (point.Y < 0 || point.Y >= Height) return false;
        DependencyObject? current = ((UIElement)_window.Content).InputHitTest(point) as DependencyObject;
        while (current != null)
        {
            if (current is ButtonBase or TextBoxBase or Thumb or Dragablz.DragablzItem) return false;
            current = VisualTreeHelper.GetParent(current);
        }
        return true;
    }

    private IntPtr WndProc(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        switch (message)
        {
            case 0x0083: // WM_NCCALCSIZE: retain the native resize sides/bottom, remove only its caption.
                if (wParam != IntPtr.Zero)
                {
                    var original = Marshal.PtrToStructure<NativeRect>(lParam);
                    DefWindowProc(hwnd, message, wParam, lParam);
                    var client = Marshal.PtrToStructure<NativeRect>(lParam);
                    uint dpi = GetDpiForWindow(hwnd);
                    client.Top = original.Top + (_window.WindowState == WindowState.Maximized
                        ? GetSystemMetricsForDpi(33, dpi) + GetSystemMetricsForDpi(92, dpi) : 0);
                    Marshal.StructureToPtr(client, lParam, false);
                    handled = true; return IntPtr.Zero;
                }
                break;
            case 0x0084: // WM_NCHITTEST
                var point = ClientPoint(lParam);
                var nativeHit = DefWindowProc(hwnd, message, wParam, lParam);
                if (_window.WindowState != WindowState.Maximized && _window.ResizeMode is ResizeMode.CanResize or ResizeMode.CanResizeWithGrip)
                {
                    double border = (GetSystemMetricsForDpi(33, GetDpiForWindow(hwnd)) + GetSystemMetricsForDpi(92, GetDpiForWindow(hwnd))) / VisualTreeHelper.GetDpi(_window).DpiScaleY;
                    if (point.Y < border)
                    {
                        GetClientRect(hwnd, out var rect);
                        double width = rect.Right / VisualTreeHelper.GetDpi(_window).DpiScaleX;
                        handled = true; return (IntPtr)(point.X < border ? 13 : point.X >= width - border ? 14 : 12);
                    }
                }
                // The OS's invisible original caption buttons must never intercept our custom row.
                if (nativeHit.ToInt64() is >= 10 and <= 17) { handled = true; return nativeHit; }
                handled = true;
                if (InMaximize(point)) return (IntPtr)9; // HTMAXBUTTON enables Windows 11 Snap Layouts.
                return IsCaption(point) ? (IntPtr)2 : (IntPtr)1;
            case 0x00A0: // WM_NCMOUSEMOVE; let DefWindowProc see HTMAXBUTTON for Snap.
                bool hover = InMaximize(ClientPoint(lParam));
                _maximize.SetNativeState(hover, hover && _pressed);
                var track = new TrackMouse { Size = Marshal.SizeOf<TrackMouse>(), Flags = 0x12, Hwnd = hwnd };
                TrackMouseEvent(ref track);
                break;
            case 0x02A2: Reset(); break; // WM_NCMOUSELEAVE
            case 0x00A1: // WM_NCLBUTTONDOWN
                if (wParam == (IntPtr)9) { _pressed = true; _maximize.SetNativeState(true, true); handled = true; }
                break;
            case 0x00A2: // WM_NCLBUTTONUP: one command, no duplicate WPF Click.
                if (_pressed || wParam == (IntPtr)9)
                {
                    bool invoke = _pressed && InMaximize(ClientPoint(lParam));
                    Reset(); handled = true; if (invoke) ToggleMaximize();
                }
                break;
            case 0x0200: if (!_pressed) _maximize.SetNativeState(false, false); break;
            case 0x001F: case 0x0215: Reset(); break; // cancel/capture changed
            // WM_CLOSE deliberately reaches WPF: its existing Closing handlers retain tray
            // preference/session confirmation, including programmatic empty-window cleanup.
            case 0x007D: UpdateState(); break; // window styles/ResizeMode changed
        }
        return IntPtr.Zero;
    }
    [StructLayout(LayoutKind.Sequential)] private struct NativePoint { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct NativeRect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct TrackMouse { public int Size, Flags; public IntPtr Hwnd; public uint HoverTime; }
    [DllImport("user32.dll")] private static extern IntPtr DefWindowProc(IntPtr h, int m, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] private static extern bool ScreenToClient(IntPtr h, ref NativePoint p);
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr h, out NativeRect r);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr h);
    [DllImport("user32.dll")] private static extern int GetSystemMetricsForDpi(int index, uint dpi);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern bool TrackMouseEvent(ref TrackMouse tracking);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr h, int attribute, ref int value, int size);
}
