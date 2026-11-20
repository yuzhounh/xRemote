using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Dragablz.Core;

namespace Dragablz
{
    internal sealed class SolitaryTabPreview : IDisposable
    {
        private const int ExtendedStyle = -20;
        private const int Transparent = 0x20;
        private const int NoActivate = 0x08000000;
        private const uint NoSize = 0x0001;
        private const uint NoZOrder = 0x0004;
        private const uint NoActivatePosition = 0x0010;
        private const int Escape = 0x1b;
        private const int SwapMouseButtons = 23;
        private const int LeftButton = 1;
        private const int RightButton = 2;

        private readonly Window _source;
        private readonly IntPtr _sourceHandle;
        private readonly Popup _popup;
        private readonly Border _visual;
        private readonly DispatcherTimer _escapeTimer;
        private readonly IntPtr _popupHandle;
        private readonly Vector _frameAnchor;
        private IntPtr _region;
        private bool _collapsed;
        private bool _escapeRequested;

        public SolitaryTabPreview(Window source, DragablzItem item, Thumb thumb)
        {
            _source = source;
            _sourceHandle = new WindowInteropHelper(source).Handle;
            var anchor = item.PointToScreen(item.MouseAtDragStart);
            Native.GetWindowRect(_sourceHandle, out var bounds);
            _frameAnchor = anchor - new Point(bounds.left, bounds.top);
            _visual = new Border
            {
                Width = item.ActualWidth,
                Height = item.ActualHeight,
                Background = new VisualBrush(item) { Stretch = Stretch.Fill },
                IsHitTestVisible = false
            };
            _popup = new Popup
            {
                AllowsTransparency = true,
                StaysOpen = true,
                Placement = PlacementMode.AbsolutePoint,
                PlacementTarget = item,
                Child = _visual,
                IsHitTestVisible = false
            };
            _popup.IsOpen = true;
            _popupHandle = (PresentationSource.FromVisual(_visual) as HwndSource)?.Handle ?? IntPtr.Zero;
            if (_popupHandle != IntPtr.Zero)
            {
                var flags = Native.GetWindowLong(_popupHandle, ExtendedStyle);
                Native.SetWindowLong(_popupHandle, ExtendedStyle, flags | Transparent | NoActivate);
                CollapseSource();
            }

            _escapeTimer = new DispatcherTimer(DispatcherPriority.Input, source.Dispatcher)
            {
                Interval = TimeSpan.FromMilliseconds(15)
            };
            _escapeTimer.Tick += (_, _) =>
            {
                if ((Native.GetAsyncKeyState(Escape) & 0x8000) != 0)
                {
                    _escapeRequested = true;
                    thumb.CancelDrag();
                }
            };
            _escapeTimer.Start();
        }

        public bool IsCollapsed => _collapsed;

        public bool WasCanceled(bool thumbCanceled)
        {
            if (_escapeRequested || (Native.GetAsyncKeyState(Escape) & 0x8000) != 0)
                return true;
            // WPF can report lost capture on mouse-up when the frame has an empty region.
            var primaryButton = Native.GetSystemMetrics(SwapMouseButtons) == 0 ? LeftButton : RightButton;
            return thumbCanceled && (Native.GetAsyncKeyState(primaryButton) & 0x8000) != 0;
        }

        private void CollapseSource()
        {
            _region = Native.CreateRectRgn(0, 0, 0, 0);
            if (_region != IntPtr.Zero && Native.GetWindowRgn(_sourceHandle, _region) == 0)
            {
                Native.DeleteObject(_region);
                _region = IntPtr.Zero;
            }
            var empty = Native.CreateRectRgn(0, 0, 0, 0);
            _collapsed = empty != IntPtr.Zero && Native.SetWindowRgn(_sourceHandle, empty, true) != 0;
            if (!_collapsed && empty != IntPtr.Zero)
                Native.DeleteObject(empty);
        }

        public void Move(Point position, Size size)
        {
            if (_popupHandle == IntPtr.Zero) return;
            _visual.Width = size.Width;
            _visual.Height = size.Height;
            Native.SetWindowPos(_popupHandle, new IntPtr(-1), (int)Math.Round(position.X),
                (int)Math.Round(position.Y), 0, 0, NoSize | NoActivatePosition);
        }

        public void PlaceSource(Point cursor)
        {
            if (_source.WindowState == WindowState.Maximized) _source.WindowState = WindowState.Normal;
            var origin = cursor - _frameAnchor;
            Native.SetWindowPos(_sourceHandle, IntPtr.Zero, (int)Math.Round(origin.X), (int)Math.Round(origin.Y),
                0, 0, NoSize | NoZOrder | NoActivatePosition);
        }

        public void Dispose()
        {
            _escapeTimer.Stop();
            _popup.IsOpen = false;
            if (_collapsed && Native.SetWindowRgn(_sourceHandle, _region, true) != 0)
                _region = IntPtr.Zero;
            if (_region != IntPtr.Zero)
                Native.DeleteObject(_region);
            _region = IntPtr.Zero;
            _collapsed = false;
        }
    }
}
