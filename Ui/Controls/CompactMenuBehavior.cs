using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;

namespace _1RM.Controls;

// These first-level entries live in a Popup/StackPanel, not a MenuBase.
// Explicit opening keeps submenu behavior independent of the default Menu template.
public static class CompactMenuBehavior
{
    private static readonly DependencyProperty SessionProperty = DependencyProperty.RegisterAttached(
        "Session", typeof(MenuSession), typeof(CompactMenuBehavior));

    public static void Attach(Popup popup, ToggleButton anchor, Panel panel)
    {
        if (panel.GetValue(SessionProperty) is MenuSession) return;
        panel.SetValue(SessionProperty, new MenuSession(popup, anchor, panel));
    }

    private static MenuSession? SessionFor(MenuItem item) =>
        item.Parent is Panel panel ? panel.GetValue(SessionProperty) as MenuSession : null;

    // Measure the real localized templates, including checkmarks and shortcuts.
    // Both popup shells have the same padding, so equal row widths give equal cards.
    public static void SynchronizeWidths(Panel panel)
    {
        var roots = panel.Children.OfType<MenuItem>().ToArray();
        var entries = roots.Concat(roots.SelectMany(root => root.Items.OfType<MenuItem>())).ToArray();
        foreach (var entry in entries) entry.ClearValue(FrameworkElement.MinWidthProperty);
        double width = 0;
        foreach (var entry in entries)
        {
            entry.ApplyTemplate();
            entry.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            width = System.Math.Max(width, entry.DesiredSize.Width);
        }
        foreach (var entry in entries) entry.MinWidth = System.Math.Ceiling(width);
    }

    public static readonly DependencyProperty EnabledProperty = DependencyProperty.RegisterAttached("Enabled", typeof(bool), typeof(CompactMenuBehavior),
        new PropertyMetadata(false, (d, e) =>
        {
            if (d is not MenuItem item || !(bool)e.NewValue) return;
            item.MouseEnter += (_, _) => { if (SessionFor(item) is { } session) session.Hover(item); else Open(item); };
            item.MouseLeave += (_, _) => SessionFor(item)?.Leave(item);
            item.PreviewMouseLeftButtonDown += (_, args) =>
            {
                SessionFor(item)?.MouseInput();
                if (item.HasItems && BelongsTo(item, args.OriginalSource)) { item.Focus(); Open(item); args.Handled = true; }
            };
            item.PreviewKeyDown += (_, args) =>
            {
                if (SessionFor(item)?.KeyDown(item, args) == true) return;
                if (item.HasItems && BelongsTo(item, args.OriginalSource) && args.Key is Key.Right or Key.Enter or Key.Space) { Open(item); args.Handled = true; }
            };
            item.AddHandler(MenuItem.ClickEvent, new RoutedEventHandler((_, args) =>
            {
                if (args.OriginalSource is MenuItem { HasItems: false }) SessionFor(item)?.Invoked();
            }));
        }));
    public static void SetEnabled(DependencyObject target, bool value) => target.SetValue(EnabledProperty, value);
    public static bool GetEnabled(DependencyObject target) => (bool)target.GetValue(EnabledProperty);
    private static bool BelongsTo(MenuItem item, object source)
    {
        for (var current = source as DependencyObject; current != null; current = current is System.Windows.Media.Visual
                 ? System.Windows.Media.VisualTreeHelper.GetParent(current) : LogicalTreeHelper.GetParent(current))
            if (current is MenuItem nearest) return nearest == item;
        return false;
    }
    private static void Open(MenuItem item)
    {
        if (item.Parent is Panel panel)
            foreach (var sibling in panel.Children.OfType<MenuItem>().Where(s => s != item)) sibling.IsSubmenuOpen = false;
        if (item.HasItems) item.IsSubmenuOpen = true;
    }

    private sealed class MenuSession
    {
        private readonly Popup _popup;
        private readonly ToggleButton _anchor;
        private readonly Panel _panel;
        private readonly DispatcherTimer _hoverTimer = new(DispatcherPriority.Input);
        private MenuItem? _hoverTarget;
        private bool _keyboardInvocation;
        private bool _openLast;

        internal MenuSession(Popup popup, ToggleButton anchor, Panel panel)
        {
            _popup = popup; _anchor = anchor; _panel = panel;
            FocusManager.SetIsFocusScope(panel, true);
            popup.Opened += (_, _) =>
            {
                SynchronizeWidths(panel);
                QueueFocus(_openLast ? Roots().LastOrDefault() : Roots().FirstOrDefault());
                _openLast = false;
            };
            popup.Closed += (_, _) => { CancelHover(); CloseSubmenus(); };
            anchor.PreviewKeyDown += (_, args) =>
            {
                if (args.Key is not (Key.Down or Key.Up or Key.Enter or Key.F4)) return;
                _openLast = args.Key == Key.Up;
                if (popup.IsOpen) QueueFocus(_openLast ? Roots().LastOrDefault() : Roots().FirstOrDefault());
                else popup.SetCurrentValue(Popup.IsOpenProperty, true);
                args.Handled = true;
            };
            _hoverTimer.Tick += (_, _) =>
            {
                var item = _hoverTarget;
                CancelHover();
                if (popup.IsOpen && item?.IsMouseOver == true) Open(item);
            };
        }

        private MenuItem[] Roots() => _panel.Children.OfType<MenuItem>().Where(Available).ToArray();
        private static bool Available(MenuItem item) => item.IsEnabled && item.Visibility == Visibility.Visible;
        private void Focus(MenuItem item)
        {
            FocusManager.SetFocusedElement(_panel, item);
            item.Focus();
        }
        private void QueueFocus(MenuItem? item)
        {
            if (item == null) return;
            _panel.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => { if (_popup.IsOpen) Focus(item); }));
        }
        private void CloseSubmenus()
        {
            foreach (var item in _panel.Children.OfType<MenuItem>()) item.IsSubmenuOpen = false;
        }
        private void Close(bool returnFocus)
        {
            CancelHover(); CloseSubmenus(); _popup.SetCurrentValue(Popup.IsOpenProperty, false);
            if (returnFocus)
            {
                FocusManager.SetFocusedElement(FocusManager.GetFocusScope(_anchor), _anchor);
                _anchor.Focus();
            }
            _keyboardInvocation = false;
        }
        internal void MouseInput() { _keyboardInvocation = false; CancelHover(); }
        internal void Invoked() => Close(_keyboardInvocation);
        private void CancelHover() { _hoverTimer.Stop(); _hoverTarget = null; }
        internal void Leave(MenuItem item) { if (ReferenceEquals(item, _hoverTarget)) CancelHover(); }
        internal void Hover(MenuItem item)
        {
            CancelHover();
            if (item.IsSubmenuOpen) return;
            _hoverTarget = item;
            _hoverTimer.Interval = TimeSpan.FromMilliseconds(SystemParameters.MenuShowDelay);
            _hoverTimer.Start();
        }
        internal bool KeyDown(MenuItem root, KeyEventArgs args)
        {
            if (args.Key is Key.ImeProcessed or Key.System) return false;
            CancelHover();
            var current = args.OriginalSource as MenuItem ?? root;
            if (args.Key is Key.Escape or Key.Left)
            {
                if (current.IsSubmenuOpen) { current.IsSubmenuOpen = false; Focus(current); }
                else if (ItemsControl.ItemsControlFromItemContainer(current) is MenuItem parent)
                { parent.IsSubmenuOpen = false; Focus(parent); }
                else if (args.Key == Key.Escape) Close(true);
                else return false;
                args.Handled = true; return true;
            }
            if (args.Key is Key.Enter or Key.Space) _keyboardInvocation = true;
            if (BelongsTo(root, args.OriginalSource) && root.HasItems && args.Key is Key.Right or Key.Enter or Key.Space)
            {
                Open(root);
                QueueFocus(root.Items.OfType<MenuItem>().FirstOrDefault(Available));
                args.Handled = true; return true;
            }
            return false; // WPF already supplies sibling Up/Down navigation and leaf commands.
        }
    }
}
