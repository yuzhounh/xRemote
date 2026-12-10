using System;
using System.Diagnostics;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using _1RM.Model;
using _1RM.Model.Protocol;
using _1RM.Model.Protocol.Base;
using _1RM.Service;
using _1RM.Service.DataSource;
using _1RM.Utils;
using Shawn.Utils.Wpf;
using Stylet;
using VncSharpCore;

namespace _1RM.View.Host.ProtocolHosts
{
    public sealed partial class VncHost : HostBase
    {
        private readonly VNC _vncBase;
        private int _closeRequested;
        private bool IsClosing => Volatile.Read(ref _closeRequested) != 0;
        private CancellationTokenSource? _connectAttempt;
        private int _connectionGeneration;
        private MacTransferWindow? _macTransfer;

        public static VncHost Create(VNC protocolServer)
        {
            VncHost? view = null;
            Execute.OnUIThreadSync(() =>
            {
                view = new VncHost(protocolServer);
            });
            return view!;
        }

        private VncHost(VNC vnc) : base(vnc, false)
        {
            InitializeComponent();
            GridMessageBox.Visibility = Visibility.Collapsed;
            GridLoading.Visibility = Visibility.Visible;


            Vnc.ConnectComplete += OnConnected;
            Vnc.ConnectionLost += OnConnectionLost;

            _vncBase = vnc;

            if (MacTransferService.MatchesMacProfile(vnc.Address, vnc.DisplayName) && vnc.GetPort() == 5900)
            {
                AddMacTransferAction("MacTransfer.CopyText", SendClipboardToMac);
                AddMacTransferAction("MacTransfer.SendFiles", SendFilesToMac);
            }

            MenuItems.Add(new System.Windows.Controls.Separator());
            MenuItems.Add(new System.Windows.Controls.MenuItem()
            {
                Header = "Ctrl + Alt + Del",
                Command = new RelayCommand((o) =>
                {
                    Vnc.SendSpecialKeys(SpecialKeys.CtrlAltDel);
                }, o => Status == ProtocolHostStatus.Connected)
            });
            MenuItems.Add(new System.Windows.Controls.MenuItem()
            {
                Header = "Ctrl + Esc",
                Command = new RelayCommand((o) =>
                {
                    Vnc.SendSpecialKeys(SpecialKeys.CtrlEsc);
                }, o => Status == ProtocolHostStatus.Connected)
            });
            MenuItems.Add(new System.Windows.Controls.MenuItem()
            {
                Header = "Alt + F4",
                Command = new RelayCommand((o) =>
                {
                    Vnc.SendSpecialKeys(SpecialKeys.AltF4);
                }, o => Status == ProtocolHostStatus.Connected)
            });
            {
                var tb = new TextBlock();
                tb.SetResourceReference(TextBlock.TextProperty, "Reconnect");
                MenuItems.Add(new System.Windows.Controls.MenuItem()
                {
                    Header = tb,
                    Command = new RelayCommand((o) => { ReConn(); })
                });
            }
            {
                var tb = new TextBlock();
                tb.SetResourceReference(TextBlock.TextProperty, "Close");
                MenuItems.Add(new System.Windows.Controls.MenuItem()
                {
                    Header = tb,
                    Command = new RelayCommand((o) => { Close(); })
                });
            }
        }

        #region Base Interface

        private void AddMacTransferAction(string key, Action action)
        {
            var item = new MenuItem { Command = new RelayCommand(_ => action(), _ => !IsClosing && Status == ProtocolHostStatus.Connected) };
            UiText.Bind(item, HeaderedItemsControl.HeaderProperty, key); MenuItems.Add(item);
        }

        private void SendClipboardToMac()
        {
            if (_macTransfer != null) { _macTransfer.Activate(); return; }
            try
            {
                if (!Clipboard.ContainsText()) { MessageBoxHelper.Info(UiText.Get("MacTransfer.Empty")); return; }
                ShowMacTransfer(new MacTransferWindow(Clipboard.GetText(TextDataFormat.UnicodeText), null));
            }
            catch (Exception exception) { MessageBoxHelper.ErrorAlert(UiText.Get("MacTransfer.Failed", exception.Message)); }
        }

        private void SendFilesToMac()
        {
            if (_macTransfer != null) { _macTransfer.Activate(); return; }
            var picker = new Microsoft.Win32.OpenFileDialog { Multiselect = true, CheckFileExists = true, Title = UiText.Get("MacTransfer.SendFiles") };
            if (picker.ShowDialog(Window.GetWindow(this)) != true) return;
            try { ShowMacTransfer(new MacTransferWindow(null, MacTransferService.PlanFiles(picker.FileNames))); }
            catch (Exception exception) { MessageBoxHelper.ErrorAlert(UiText.Get("MacTransfer.Failed", exception.Message)); }
        }

        private void ShowMacTransfer(MacTransferWindow window)
        {
            _macTransfer = window; window.Owner = Window.GetWindow(this);
            window.Closed += (_, _) => _macTransfer = null; window.Show();
        }

        public override async void Conn()
        {
            if (IsClosing || _connectAttempt != null) return;
            using var attempt = new CancellationTokenSource();
            _connectAttempt = attempt;
            try
            {
                if (Vnc.IsConnected) Vnc.Disconnect();
                _connectionGeneration++;
                Status = ProtocolHostStatus.Connecting;
                GridLoading.Visibility = Visibility.Visible;
                VncFormsHost.Visibility = Visibility.Collapsed;
                int port = _vncBase.GetPort();
                Vnc.VncPort = port > 0 ? port : 5900;
                Vnc.GetPassword = () => UnSafeStringEncipher.DecryptOrReturnOriginalString(_vncBase.Password);
                await Vnc.ConnectAsync(_vncBase.Address, false,
                    _vncBase.VncWindowResizeMode == VNC.EVncWindowResizeMode.Stretch, attempt.Token);
            }
            catch (OperationCanceledException) when (attempt.IsCancellationRequested) { }
            catch (Exception e)
            {
                if (IsClosing) return;
                _invokeOnClosedWhenDisconnected = false;
                Status = ProtocolHostStatus.Disconnected;
                VncFormsHost.Visibility = Visibility.Collapsed;
                GridLoading.Visibility = Visibility.Collapsed;
                GridMessageBox.Visibility = Visibility.Visible;

                TbMessageTitle.Visibility = Visibility.Collapsed;
                BtnReconn.Visibility = Visibility.Visible;
                TbMessage.Text = e.Message;
            }
            finally { _connectAttempt = null; }
        }

        public override void ReConn()
        {
            if (IsClosing || _connectAttempt != null) return;
            VncFormsHost.Visibility = Visibility.Collapsed;
            GridLoading.Visibility = Visibility.Visible;
            GridMessageBox.Visibility = Visibility.Collapsed;
            _invokeOnClosedWhenDisconnected = false;
            Conn();
        }

        public override void Close()
        {
            if (Interlocked.Exchange(ref _closeRequested, 1) != 0) return;
            if (Dispatcher.CheckAccess()) CloseOnDispatcher();
            else if (!Dispatcher.HasShutdownStarted) Dispatcher.BeginInvoke(new Action(CloseOnDispatcher));
        }

        private void CloseOnDispatcher()
        {
            _connectAttempt?.Cancel();
            Status = ProtocolHostStatus.Disconnected;
            Vnc.ConnectComplete -= OnConnected;
            Vnc.ConnectionLost -= OnConnectionLost;
            // The Forms host owns the child control and its native connection.
            try { VncFormsHost.Dispose(); }
            finally { base.Close(); }
        }

        public override ProtocolHostType GetProtocolHostType()
        {
            return ProtocolHostType.Native;
        }

        public override IntPtr GetHostHwnd()
        {
            return IntPtr.Zero;
        }

        #endregion Base Interface

        #region event handler

        #region connection

        private void OnConnected(object sender, EventArgs e)
        {
            if (Dispatcher.HasShutdownStarted) return;
            int generation = _connectionGeneration;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (IsClosing || generation != _connectionGeneration || !Vnc.IsConnected) return;
                _invokeOnClosedWhenDisconnected = true;
                Status = ProtocolHostStatus.Connected;
                VncFormsHost.Visibility = Visibility.Visible;
                GridLoading.Visibility = Visibility.Collapsed;
                GridMessageBox.Visibility = Visibility.Collapsed;
            }));
        }

        private bool _invokeOnClosedWhenDisconnected = true;

        private void OnConnectionLost(object? sender, EventArgs e)
        {
            if (Dispatcher.HasShutdownStarted) return;
            int generation = _connectionGeneration;
            var closeWhenDisconnected = _invokeOnClosedWhenDisconnected;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (IsClosing || generation != _connectionGeneration || Vnc.IsConnected) return;
                Status = ProtocolHostStatus.Disconnected;
                VncFormsHost.Visibility = Visibility.Collapsed;
                GridLoading.Visibility = Visibility.Collapsed;
                GridMessageBox.Visibility = Visibility.Visible;
                TbMessageTitle.Visibility = Visibility.Collapsed;
                BtnReconn.Visibility = Visibility.Visible;
                _1RM.Service.UiText.Bind(TbMessage, TextBlock.TextProperty, "Shell.ConnectionLost");
                if (closeWhenDisconnected) base.OnClosed?.Invoke(base.ConnectionId);
            }));
        }

        #endregion connection

        #endregion event handler

        private void BtnCancel_OnClick(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void BtnReconn_OnClick(object sender, RoutedEventArgs e)
        {
            ReConn();
        }
    }
}
