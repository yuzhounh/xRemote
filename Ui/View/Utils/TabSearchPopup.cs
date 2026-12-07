using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace _1RM.View.Utils;

public sealed class TabSearchPopup
{
    private const double EntryHeight = 44;
    private static readonly FontFamily PopupFont = new("Microsoft YaHei");
    public static readonly DependencyProperty IsOpenProperty = DependencyProperty.RegisterAttached(
        "IsOpen", typeof(bool), typeof(TabSearchPopup), new PropertyMetadata(false));
    public static bool GetIsOpen(DependencyObject target) => (bool)target.GetValue(IsOpenProperty);
    public static void SetIsOpen(DependencyObject target, bool value) => target.SetValue(IsOpenProperty, value);
    internal sealed record Entry(string Group, string Title, string Subtitle, ImageSource? Icon, bool Current, Action Select);
    private readonly Popup _popup;
    private readonly TextBox _search;
    private readonly ListBox _list;
    private readonly Button _anchor;
    private readonly List<Entry> _entries;
    private readonly Button _clearButton;
    private int _wheelDelta;
    private double? _pendingWheelOffset;
    private ScrollViewer? _wheelScrollViewer;
    private bool _isComposing;
    internal bool IsOpen => _popup.IsOpen;
    internal void Close() => _popup.IsOpen = false;

    internal TabSearchPopup(Window owner, Button anchor, IEnumerable<Entry> entries)
    {
        _anchor = anchor; _entries = entries.ToList();
        var screen = System.Windows.Forms.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(owner).Handle);
        var dpi = VisualTreeHelper.GetDpi(owner);
        double width = Math.Min(360, Math.Max(160, screen.WorkingArea.Width / dpi.DpiScaleX - 16));
        double maxHeight = Math.Min(600, Math.Max(120, screen.WorkingArea.Height / dpi.DpiScaleY - 16));
        _search = new TextBox { FontSize = 13, FontFamily = PopupFont, Tag = _1RM.Service.UiText.Get("Shell.TabSearchHint") };
        _search.SetResourceReference(FrameworkElement.StyleProperty, "TabSearchTextBoxStyle");
        AutomationProperties.SetName(_search, _1RM.Service.UiText.Get("Shell.TabSearchHint"));
        _search.ToolTip = CreateToolTip(_1RM.Service.UiText.Get("Shell.TabSearchHint"));
        _search.SetResourceReference(Control.ForegroundProperty, "ChromiumCaptionForegroundBrush");
        var searchButton = CreateSearchButton("Shell.Search", "M6.5,1.5 A5,5 0 1 1 6.5,11.5 A5,5 0 1 1 6.5,1.5 M10,10 L14.5,14.5");
        _clearButton = CreateSearchButton("Shell.ClearTabSearch", "M2,2 L14,14 M14,2 L2,14");
        searchButton.Click += (_, e) => { Refresh(); FocusSearch(); e.Handled = true; };
        _clearButton.Click += (_, e) => { _search.Clear(); FocusSearch(); e.Handled = true; };
        var searchGrid = new Grid { Margin = new Thickness(2, 0, 2, 0) };
        searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
        searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
        searchGrid.Children.Add(searchButton);
        Grid.SetColumn(_search, 1); searchGrid.Children.Add(_search);
        Grid.SetColumn(_clearButton, 2); searchGrid.Children.Add(_clearButton);
        var searchSurface = new Border { Child = searchGrid };
        searchSurface.SetResourceReference(FrameworkElement.StyleProperty, "TabSearchSurfaceStyle");
        _list = new ListBox { Margin = new Thickness(0, 8, -10, 0), BorderThickness = new Thickness(0), Background = Brushes.Transparent,
            MaxHeight = Math.Max(EntryHeight, maxHeight - 66), HorizontalContentAlignment = HorizontalAlignment.Stretch,
            FontFamily = PopupFont, FontSize = 13 };
        _list.SetResourceReference(Control.ForegroundProperty, "ChromiumCaptionForegroundBrush");
        ScrollViewer.SetCanContentScroll(_list, false);
        ScrollViewer.SetHorizontalScrollBarVisibility(_list, ScrollBarVisibility.Disabled);
        ScrollViewer.SetVerticalScrollBarVisibility(_list, ScrollBarVisibility.Auto);
        var body = new StackPanel(); body.Children.Add(searchSurface); body.Children.Add(_list);
        var surface = new Border { Width = width, MaxHeight = maxHeight, CornerRadius = new CornerRadius(12), Padding = new Thickness(12),
            BorderThickness = new Thickness(1), Child = body };
        surface.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/1Remote;component/Resources/Theme/TabSearch.xaml")
        });
        surface.SetResourceReference(Border.BackgroundProperty, "ChromiumPanelBrush");
        surface.SetResourceReference(Border.BorderBrushProperty, "MenuBorderBrush");
        surface.SetResourceReference(TextElementForegroundProperty, "ChromiumCaptionForegroundBrush");
        surface.SetValue(System.Windows.Documents.TextElement.FontFamilyProperty, PopupFont);
        _popup = new Popup { PlacementTarget = anchor, Placement = PlacementMode.Custom,
            CustomPopupPlacementCallback = (_, targetSize, _) => new[] {
                new CustomPopupPlacement(new Point(0, targetSize.Height + anchor.Margin.Bottom + 6), PopupPrimaryAxis.Horizontal) },
            AllowsTransparency = true, StaysOpen = false, Child = surface, PopupAnimation = PopupAnimation.None };
        _popup.Opened += (_, _) => { SetIsOpen(anchor, true); _search.Focus(); Keyboard.Focus(_search); };
        EventHandler closeOnMove = (_, _) => Close();
        owner.LocationChanged += closeOnMove;
        owner.StateChanged += closeOnMove;
        _popup.Closed += (_, _) =>
        {
            SetIsOpen(anchor, false);
            owner.LocationChanged -= closeOnMove; owner.StateChanged -= closeOnMove;
        };
        _search.TextChanged += (_, _) => Refresh();
        TextCompositionManager.AddPreviewTextInputStartHandler(_search, (_, _) => _isComposing = true);
        TextCompositionManager.AddPreviewTextInputUpdateHandler(_search, (_, e) =>
            _isComposing = !string.IsNullOrEmpty(e.TextComposition.CompositionText) || !string.IsNullOrEmpty(e.TextComposition.SystemCompositionText));
        TextCompositionManager.AddPreviewTextInputHandler(_search, (_, _) => _isComposing = false);
        _search.LostKeyboardFocus += (_, _) => _isComposing = false;
        surface.PreviewKeyDown += OnKeyDown;
        surface.PreviewMouseWheel += OnMouseWheel;
        _list.PreviewMouseLeftButtonUp += (_, e) =>
        {
            // A header/scrollbar click must not activate the previously selected connection.
            if (e.OriginalSource is DependencyObject source &&
                ItemsControl.ContainerFromElement(_list, source) is ListBoxItem { Tag: Entry entry })
            { Close(); entry.Select(); e.Handled = true; }
        };
        Refresh(); _popup.IsOpen = true;
    }
    private static readonly DependencyProperty TextElementForegroundProperty = System.Windows.Documents.TextElement.ForegroundProperty;

    private void Refresh()
    {
        if (_clearButton != null)
        {
            bool hasText = _search.Text.Length > 0;
            _clearButton.Visibility = hasText ? Visibility.Visible : Visibility.Hidden;
            _clearButton.IsEnabled = hasText;
        }
        _wheelDelta = 0;
        _pendingWheelOffset = null;
        string query = _search.Text.Trim();
        _list.Items.Clear();
        foreach (var group in _entries.Where(x => query.Length == 0 ||
                     (x.Title + " " + x.Subtitle).Contains(query, StringComparison.CurrentCultureIgnoreCase)).GroupBy(x => x.Group))
        {
            _list.Items.Add(new ListBoxItem { IsEnabled = false, Focusable = false, Height = 20, Padding = new Thickness(4, 0, 4, 0),
                Margin = new Thickness(0, _list.Items.Count == 0 ? 0 : 8, 0, 0), Content = new TextBlock { Text = group.Key, FontSize = 12, FontFamily = PopupFont, Opacity = .65 } });
            foreach (var entry in group)
            {
                var row = new Grid { Height = EntryHeight };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.Children.Add(new Image { Width = 16, Height = 16, Source = entry.Icon, VerticalAlignment = VerticalAlignment.Center });
                var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                text.Children.Add(new TextBlock { Text = entry.Title, FontSize = 13, FontFamily = PopupFont, TextTrimming = TextTrimming.CharacterEllipsis });
                if (!string.IsNullOrWhiteSpace(entry.Subtitle)) text.Children.Add(new TextBlock { Text = entry.Subtitle, FontSize = 12, FontFamily = PopupFont, Opacity = .65, TextTrimming = TextTrimming.CharacterEllipsis });
                Grid.SetColumn(text, 1); row.Children.Add(text);
                var item = new ListBoxItem { Content = row, Tag = entry, Padding = new Thickness(4, 0, 4, 0),
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    ToolTip = CreateToolTip(string.IsNullOrWhiteSpace(entry.Subtitle) ? entry.Title : entry.Title + Environment.NewLine + entry.Subtitle) };
                var template = new ControlTemplate(typeof(ListBoxItem));
                var border = new FrameworkElementFactory(typeof(Border)); border.Name = "Row";
                border.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
                border.SetValue(Border.BackgroundProperty, entry.Current ? ownerBrush() : Brushes.Transparent);
                var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
                presenter.SetValue(ContentPresenter.MarginProperty, new Thickness(4, 0, 4, 0)); border.AppendChild(presenter); template.VisualTree = border;
                foreach (var property in new[] { UIElement.IsMouseOverProperty, ListBoxItem.IsSelectedProperty, UIElement.IsKeyboardFocusWithinProperty })
                {
                    var trigger = new Trigger { Property = property, Value = true };
                    var highlight = ownerBrush().CloneCurrentValue();
                    if (!entry.Current) highlight.Opacity *= .55;
                    trigger.Setters.Add(new Setter(Border.BackgroundProperty, highlight, "Row")); template.Triggers.Add(trigger);
                }
                item.Template = template;
                AutomationProperties.SetName(item, entry.Title);
                if (entry.Current) AutomationProperties.SetItemStatus(item, _1RM.Service.UiText.Get("Shell.CurrentTabs"));
                _list.Items.Add(item);
            }
        }
        if (_list.Items.Count == 0) _list.Items.Add(new ListBoxItem { IsEnabled = false, Height = EntryHeight, Content = _1RM.Service.UiText.Get("Shell.TabSearchEmpty") });
        var current = _list.Items.OfType<ListBoxItem>().FirstOrDefault(x => x.Tag is Entry { Current: true })
            ?? _list.Items.OfType<ListBoxItem>().FirstOrDefault(x => x.Tag is Entry);
        _list.SelectedItem = current;
        FindScrollViewer(_list)?.ScrollToTop();
        Brush ownerBrush() => (_anchor.TryFindResource("ChromiumCaptionHoverBrush") as Brush) ?? Brushes.LightGray;
    }
    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (_isComposing || e.Key == Key.ImeProcessed) return;
        if (e.Key == Key.Escape)
        {
            if (_search.Text.Length > 0) { _search.Clear(); FocusSearch(); }
            else { Close(); _anchor.Focus(); }
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && (Keyboard.FocusedElement is ButtonBase || e.OriginalSource is ButtonBase)) return;
        else if (e.Key == Key.Enter && _list.SelectedItem is ListBoxItem { Tag: Entry entry })
        { Close(); entry.Select(); e.Handled = true; }
        else if (e.Key is Key.Down or Key.Up or Key.PageDown or Key.PageUp or Key.Home or Key.End)
        {
            _pendingWheelOffset = null;
            var choices = _list.Items.OfType<ListBoxItem>().Where(x => x.Tag is Entry).ToArray();
            if (choices.Length == 0) return;
            int index = Array.IndexOf(choices, _list.SelectedItem as ListBoxItem);
            int page = Math.Max(1, (int)(_list.ActualHeight / EntryHeight) - 1);
            index = e.Key switch
            {
                Key.Home => 0,
                Key.End => choices.Length - 1,
                Key.PageUp => Math.Max(0, index - page),
                Key.PageDown => Math.Min(choices.Length - 1, index + page),
                Key.Down => Math.Min(choices.Length - 1, index + 1),
                _ => Math.Max(0, index - 1)
            };
            _list.SelectedItem = choices[index];
            _list.ScrollIntoView(_list.SelectedItem); e.Handled = true;
            if (e.Key == Key.Home) FindScrollViewer(_list)?.ScrollToTop();
            else if (e.Key == Key.End) FindScrollViewer(_list)?.ScrollToBottom();
        }
    }

    private void OnMouseWheel(object sender, MouseWheelEventArgs e)
    {
        var scroll = FindScrollViewer(_list);
        if (scroll == null) return;
        ScrollWheel(scroll, e.Delta, SystemParameters.WheelScrollLines);
        e.Handled = true;
    }

    private void ScrollWheel(ScrollViewer scroll, int delta, int lines)
    {
        if (!ReferenceEquals(_wheelScrollViewer, scroll))
        {
            if (_wheelScrollViewer != null)
            {
                _wheelScrollViewer.ScrollChanged -= OnWheelScrollChanged;
                _wheelScrollViewer.PreviewMouseDown -= OnWheelPointerDown;
            }
            _wheelScrollViewer = scroll;
            scroll.ScrollChanged += OnWheelScrollChanged;
            scroll.PreviewMouseDown += OnWheelPointerDown;
            _pendingWheelOffset = null;
        }
        _wheelDelta += delta;
        int steps = _wheelDelta / Mouse.MouseWheelDeltaForOneLine;
        _wheelDelta %= Mouse.MouseWheelDeltaForOneLine;
        if (steps == 0 || lines == 0) return;
        // ScrollContentPresenter uses 16 DIP per physical line, not the 44 DIP row height.
        double distance = lines < 0 ? scroll.ViewportHeight : 16.0 * lines;
        // ScrollToVerticalOffset is queued too; accumulate against the requested target
        // until ScrollChanged reaches the latest target, so rapid input is not lost.
        double offset = _pendingWheelOffset ?? scroll.VerticalOffset;
        double target = Math.Clamp(offset - steps * distance, 0, scroll.ScrollableHeight);
        if (target == offset) return;
        _pendingWheelOffset = target;
        scroll.ScrollToVerticalOffset(target);
    }

    private void OnWheelScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (e.ViewportHeightChange != 0 || e.ExtentHeightChange != 0 ||
            _pendingWheelOffset is double target && Math.Abs(e.VerticalOffset - target) < .01)
            _pendingWheelOffset = null;
    }

    private void OnWheelPointerDown(object sender, MouseButtonEventArgs e) => _pendingWheelOffset = null;

    private static ScrollViewer? FindScrollViewer(DependencyObject root)
    {
        if (root is ScrollViewer scroll) return scroll;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            if (FindScrollViewer(VisualTreeHelper.GetChild(root, i)) is { } child) return child;
        return null;
    }

    private static ToolTip CreateToolTip(string text) => new()
    {
        Content = text, FontFamily = PopupFont, FontSize = 12
    };

    private void FocusSearch()
    {
        _search.Focus();
        Keyboard.Focus(_search);
    }

    private static Button CreateSearchButton(string labelKey, string geometry)
    {
        var button = new Button { FontFamily = PopupFont, FontSize = 13, ToolTip = CreateToolTip(_1RM.Service.UiText.Get(labelKey)) };
        button.SetResourceReference(FrameworkElement.StyleProperty, "TabSearchIconButtonStyle");
        AutomationProperties.SetName(button, _1RM.Service.UiText.Get(labelKey));
        var icon = new System.Windows.Shapes.Path
        {
            Width = 16, Height = 16, Stretch = Stretch.Uniform, Data = Geometry.Parse(geometry), StrokeThickness = 1.3,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, IsHitTestVisible = false
        };
        icon.SetBinding(System.Windows.Shapes.Shape.StrokeProperty, new System.Windows.Data.Binding(nameof(Control.Foreground)) { Source = button });
        button.Content = icon;
        return button;
    }
}
