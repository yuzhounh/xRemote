using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using _1RM.Service;
using _1RM.Service.Locality;
using _1RM.Utils;
using Shawn.Utils.Wpf.Controls;
using Stylet;
using System.Diagnostics;
using System.Linq;
using Shawn.Utils;
using Shawn.Utils.Wpf;
using _1RM.View.Host.ProtocolHosts;
using _1RM.Model;
using Dragablz;
using _1RM.View.Utils;
using _1RM.Controls;

namespace _1RM.View.Host
{
    public partial class TabWindowView
    {
        public const double TITLE_BAR_HEIGHT = 40;

        public static readonly DependencyProperty NativeCaptionHeightProperty = DependencyProperty.Register(
            nameof(NativeCaptionHeight), typeof(double), typeof(TabWindowView), new PropertyMetadata(TITLE_BAR_HEIGHT));
        public double NativeCaptionHeight
        {
            get => (double)GetValue(NativeCaptionHeightProperty);
            private set => SetValue(NativeCaptionHeightProperty, value);
        }
        public static readonly DependencyProperty NativeCaptionReservedWidthProperty = DependencyProperty.Register(
            nameof(NativeCaptionReservedWidth), typeof(double), typeof(TabWindowView), new PropertyMetadata(4 * ChromiumTitleBar.ButtonWidth));
        public double NativeCaptionReservedWidth
        {
            get => (double)GetValue(NativeCaptionReservedWidthProperty);
            private set => SetValue(NativeCaptionReservedWidthProperty, value);
        }
        private readonly ChromiumTitleBar _chromiumTitleBar;

        protected readonly TabWindowViewModel Vm;
        public string Token => Vm.Token;

        private IntPtr _myHandle = IntPtr.Zero;
        private System.Windows.Interop.HwndSource? _hwndSource;
        private System.Windows.Interop.HwndSourceHook? _wndProcHook;
        private bool _separatorUpdatePending;

        internal TabItemViewModel[] OrderedSessionItems()
        {
            var ordered = TabablzControl.GetOrderedHeaders()?
                .Select(x => x.DataContext as TabItemViewModel ?? x.Content as TabItemViewModel)
                .OfType<TabItemViewModel>().Where(Vm.Items.Contains).ToArray();
            return ordered?.Length == Vm.Items.Count ? ordered : Vm.Items.ToArray();
        }

        private void QueueTabSeparatorUpdate()
        {
            if (_separatorUpdatePending) return;
            _separatorUpdatePending = true;
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() =>
            {
                _separatorUpdatePending = false;
                IoC.Get<SessionControlService>().QueueWorkspaceSave();
                var headers = TabablzControl.GetOrderedHeaders()?.ToArray();
                if (headers == null) return;
                for (var i = 0; i < headers.Length; i++)
                    ChromeTabBackground.SetShowSeparator(headers[i], !headers[i].IsSelected
                        && !(i + 1 < headers.Length && headers[i + 1].IsSelected));
            }));
        }

        private TabSearchPopup? _tabSearch;
        private void RecentConnections_OnClick(object sender, RoutedEventArgs e)
        {
            if (sender is not Button button) return;
            if (_tabSearch?.IsOpen == true) { _tabSearch.Close(); return; }
            _tabSearch = new TabSearchPopup(this, button, GetTabSearchEntries());
        }

        private System.Collections.Generic.IEnumerable<TabSearchPopup.Entry> GetTabSearchEntries()
        {
            var orderedTabs = TabablzControl.GetOrderedHeaders()?
                .Select(x => x.DataContext as TabItemViewModel ?? x.Content as TabItemViewModel)
                .OfType<TabItemViewModel>().Where(Vm.Items.Contains).ToArray();
            var tabs = orderedTabs is { Length: > 0 } ? orderedTabs : Vm.Items.ToArray();
            foreach (var tab in tabs)
            {
                yield return new TabSearchPopup.Entry(_1RM.Service.UiText.Get("Shell.CurrentTabs"), tab.DisplayName,
                    tab.Content.ProtocolServer.SubTitle, tab.IconImg, ReferenceEquals(tab, Vm.SelectedItem), () =>
                {
                    if (!Vm.Items.Contains(tab)) return;
                    Vm.SelectedItem = tab; Activate();
                });
            }
            var openIds = tabs.Select(x => x.Content.ProtocolServer.Id).ToHashSet();
            var recent = IoC.Get<GlobalData>().VmItemList
                .Select(x => new { Server = x.Server, Last = LocalityConnectRecorder.SuccessfulConnectTimeGet(x.Server) })
                .Where(x => x.Last > DateTime.MinValue && !openIds.Contains(x.Server.Id))
                .OrderByDescending(x => x.Last).Take(8).ToArray();
            foreach (var entry in recent)
            {
                var server = entry.Server;
                yield return new TabSearchPopup.Entry(_1RM.Service.UiText.Get("Shell.Recent"), server.DisplayName,
                    server.SubTitle, server.IconImg, false, () =>
                    {
                        // A connection opened while this popup was visible must only be focused.
                        var existing = Vm.Items.FirstOrDefault(x => x.Content.ProtocolServer.Id == server.Id);
                        if (existing != null) { Vm.SelectedItem = existing; Activate(); return; }
                        GlobalEventHelper.OnRequestServerConnect?.Invoke(server, fromView: "Recent connections", assignTabToken: Vm.Token);
                    });
            }
        }



        public TabWindowView()
        {
            InitializeComponent();
            Vm = new TabWindowViewModel(this);
            DataContext = Vm;
            _chromiumTitleBar = new ChromiumTitleBar(this, CaptionMinimize, CaptionMaximize, CaptionClose,
                () => Vm.CmdCloseAll.Execute(null));
            Vm.Items.CollectionChanged += (_, _) => QueueTabSeparatorUpdate();
            TabablzControl.AddHandler(DragablzItem.LogicalIndexChangedEvent,
                new RoutedPropertyChangedEventHandler<int>((_, _) => QueueTabSeparatorUpdate()));

            this.MinWidth = 360;
            this.MinHeight = 300;
            this.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            this.WindowStyle = WindowStyle.SingleBorderWindow;

            Focusable = true;
            this.Loaded += (_, _) =>
            {
                // Bind to the actual prefix button after template creation. Window-level
                // routed event Source may be retargeted by the tab control/template.
                if (TabablzControl.HeaderPrefixContent is Panel prefix)
                    foreach (var button in prefix.Children.OfType<Button>().Where(x => x.Tag as string == "RecentConnections"))
                    {
                        button.Click -= RecentConnections_OnClick;
                        button.Click += RecentConnections_OnClick;
                    }
                InitWindowSizeOnLoaded();
                TimerInitOnLoaded();
                QueueTabSeparatorUpdate();
                _myHandle = new WindowInteropHelper(this).Handle;
                Keyboard.Focus(this);

                _hwndSource = System.Windows.Interop.HwndSource.FromHwnd(_myHandle);
                _wndProcHook = new System.Windows.Interop.HwndSourceHook(AdditionalWndProc);
                _hwndSource?.AddHook(_wndProcHook);

                // remember window size when size changed
                SizeChanged += (_, _) =>
                {
                    if (this.WindowState == WindowState.Normal)
                    {
                        IoC.Get<LocalityService>().TabWindowWidth = this.ActualWidth;
                        IoC.Get<LocalityService>().TabWindowHeight = this.ActualHeight;
                    }
                    SimpleLogHelper.DebugInfo($"(Window size changed) Tab size change to:W = {this.ActualWidth}, H = {this.ActualHeight}");
                };

                StateChanged += delegate
                {
                    if (this.WindowState == WindowState.Minimized)
                    {
                        Vm?.SelectedItem?.Content?.ToggleAutoResize(false);
                        return;
                    }

                    if (Vm.SelectedItem?.Content.CanResizeNow() != true)
                    {
                        return;
                    }
                    Vm?.SelectedItem?.Content?.ToggleAutoResize(true);
                    IoC.Get<LocalityService>().TabWindowState = this.WindowState;
                    SimpleLogHelper.DebugInfo($"(Window state changed) Tab size change to:W = {this.ActualWidth}, H = {this.ActualHeight}");
                };


                Closing += (_, args) =>
                {
                    if (this.GetViewModel().Items.Count > 0
                        && App.ExitingFlag == false
                        && IoC.Get<ConfigurationService>().General.ConfirmBeforeClosingSession == true
                        && false == MessageBoxHelper.Confirm(IoC.Translate("Are you sure you want to close the connection?"), ownerViewModel: Vm))
                    {
                        args.Cancel = true;
                    }
                };


                Closed += (_, _) =>
                {
                    _hwndSource?.RemoveHook(_wndProcHook);
                    TimerDispose();
                    try
                    {
                        var ids = Vm.Items.Select(x => x.Content.ConnectionId).ToArray();
                        if (ids.Length > 0)
                        {
                            IoC.Get<SessionControlService>().CloseProtocolHostAsync(ids);
                        }
                        Vm?.Dispose();
                    }
                    finally
                    {
                        DataContext = null;
                        System.Diagnostics.Process.GetCurrentProcess().MinWorkingSet = System.Diagnostics.Process.GetCurrentProcess().MinWorkingSet;
                    }
                };


                this.Activated += (_, _) =>
                {
                    this.StopFlashingWindow();
                    // Ensure taskbar icon is visible when window is activated (fixes Win11 issue where taskbar icon disappears when window loses focus)
                    this.ShowInTaskbar = true;
                };

                if (IoC.Get<LocalityService>().TabWindowState != System.Windows.WindowState.Minimized)
                {
                    this.WindowState = IoC.Get<LocalityService>().TabWindowState;
                }
            };
        }

        private IntPtr AdditionalWndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            // Persist placement and restore integrated-app focus after native caption dragging.
            if (msg == 0x0232 && WindowState == WindowState.Normal) // WM_EXITSIZEMOVE
            {
                IoC.Get<LocalityService>().TabWindowTop = Top;
                IoC.Get<LocalityService>().TabWindowLeft = Left;
                if (Vm?.SelectedItem?.Content?.GetProtocolHostType() != ProtocolHostType.Integrate)
                    RunForIntegrate();
            }
            return IntPtr.Zero;
        }

        private void InitWindowSizeOnLoaded()
        {
            var screenEx = ScreenInfoEx.GetCurrentScreenBySystemPosition(ScreenInfoEx.GetMouseSystemPosition());
            var leftTopOfCurrentScreen = new Point(screenEx.VirtualWorkingArea.X, screenEx.VirtualWorkingArea.Y);
            var rightBottomOfCurrentScreen = new Point(screenEx.VirtualWorkingArea.X + screenEx.VirtualWorkingArea.Width, screenEx.VirtualWorkingArea.Y + screenEx.VirtualWorkingArea.Height);
            if (WindowState == System.Windows.WindowState.Maximized)
            {

            }
            else
            {
                this.WindowStartupLocation = WindowStartupLocation.Manual;
                this.Width = IoC.Get<LocalityService>().TabWindowWidth;
                this.Height = IoC.Get<LocalityService>().TabWindowHeight;
                // check current screen size
                if (IoC.Get<LocalityService>().TabWindowTop <= leftTopOfCurrentScreen.Y - TITLE_BAR_HEIGHT                                // check if the title bar outside the screen.
                    || IoC.Get<LocalityService>().TabWindowTop > rightBottomOfCurrentScreen.Y                                             // check if the title bar outside the screen.
                    || IoC.Get<LocalityService>().TabWindowLeft > rightBottomOfCurrentScreen.X                                            // check if the title bar outside the screen.
                    || IoC.Get<LocalityService>().TabWindowLeft + IoC.Get<LocalityService>().TabWindowWidth < leftTopOfCurrentScreen.X              // check if the title bar outside the screen.
                    || IoC.Get<LocalityService>().TabWindowTop + IoC.Get<LocalityService>().TabWindowHeight / 2 < leftTopOfCurrentScreen.Y          // check if the center of tab window local in current screen
                    || IoC.Get<LocalityService>().TabWindowTop + IoC.Get<LocalityService>().TabWindowHeight / 2 > rightBottomOfCurrentScreen.Y      // check if the center of tab window local in current screen
                    || IoC.Get<LocalityService>().TabWindowLeft + IoC.Get<LocalityService>().TabWindowWidth / 2 < leftTopOfCurrentScreen.X          // check if the center of tab window local in current screen
                    || IoC.Get<LocalityService>().TabWindowLeft + IoC.Get<LocalityService>().TabWindowWidth / 2 > rightBottomOfCurrentScreen.X      // check if the center of tab window local in current screen
                   )
                {
                    // default width & height
                    if (this.Width >= screenEx.VirtualWorkingArea.Width)
                        this.Width = Math.Min(screenEx.VirtualWorkingArea.Width * 0.8, this.Width * 0.8);
                    if (this.Height >= screenEx.VirtualWorkingArea.Height)
                        this.Height = Math.Min(screenEx.VirtualWorkingArea.Height * 0.8, this.Height * 0.8);
                    // default top & left
                    this.Top = screenEx.VirtualWorkingAreaCenter.Y - this.Height / 2;
                    this.Left = screenEx.VirtualWorkingAreaCenter.X - this.Width / 2;
                }
                else
                {
                    this.Top = IoC.Get<LocalityService>().TabWindowTop;
                    this.Left = IoC.Get<LocalityService>().TabWindowLeft;
                }
            }
        }

        protected virtual void TabablzControl_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            QueueTabSeparatorUpdate();
            if (Vm?.SelectedItem?.Content != null)
            {
                this.Icon = IoC.Get<ConfigurationService>().General.ShowSessionIconInSessionWindow ?
                    Vm.SelectedItem.Content.ProtocolServer.IconImg : null;
            }
        }

        public TabWindowViewModel GetViewModel()
        {
            return Vm;
        }

        public Size GetTabContentSize(bool withoutBorderColor)
        {
            var size = new Size(800, 600);
            Execute.OnUIThreadSync(() =>
            {
                if (!this.IsLoaded || TabablzControl == null) return;
                Debug.Assert(this.Resources["TabContentBorderWithColor"] != null);
                Debug.Assert(this.Resources["TabContentBorderWithOutColor"] != null);
                var tabContentBorderWithColor = (Thickness)this.Resources["TabContentBorderWithColor"];
                var tabContentBorderWithOutColor = (Thickness)this.Resources["TabContentBorderWithOutColor"];

                double actualWidth = TabablzControl.ActualWidth;
                double actualHeight = TabablzControl.ActualHeight;
                double border1 = withoutBorderColor ? tabContentBorderWithOutColor.Left + tabContentBorderWithOutColor.Right : tabContentBorderWithColor.Left + tabContentBorderWithColor.Right;
                double border2 = withoutBorderColor ? tabContentBorderWithOutColor.Top + tabContentBorderWithOutColor.Bottom : tabContentBorderWithColor.Top + tabContentBorderWithColor.Bottom;
                size.Width = actualWidth - border1;
                size.Height = actualHeight - NativeCaptionHeight - border2;
            });
            return size;
        }



        private void TabablzControl_OnPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            var t = sender.GetType();
            SimpleLogHelper.DebugWarning(t);
            // focus to be on the integrated exe after clicking on the WPF window.
            RunForIntegrate();
        }

    }
}
