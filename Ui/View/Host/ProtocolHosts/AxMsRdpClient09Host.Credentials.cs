using System;
using System.Threading;
using System.Windows;
using AxMSTSCLib;
using _1RM.Service;
using _1RM.Utils;
using Shawn.Utils;
using Shawn.Utils.Wpf;
using Stylet;

namespace _1RM.View.Host.ProtocolHosts;

public sealed partial class AxMsRdpClient09Host
{
    private readonly CancellationTokenSource _credentialPromptCancellation = new();
    private bool _credentialRetryPending;
    private bool _credentialsRejected;
    private bool _logonBlocked;

    private void OnRdpClientLogonError(object sender, IMsTscAxEvents_OnLogonErrorEvent e)
    {
        if (_loginCompleted) return;
        if (RdpCredentialRetryPolicy.IsInvalidLogon(e.lError)) QueueCredentialRetry();
        else if (RdpCredentialRetryPolicy.IsBlockedLogon(e.lError))
        {
            _rdpSettings.SavePasswordAfterLogin = null;
            _logonBlocked = true;
            if (_rdpClient != null) _rdpClient.AdvancedSettings5.EnableAutoReconnect = false;
        }
    }

    private void QueueCredentialRetry()
    {
        if (_credentialRetryPending || _credentialPromptCancellation.IsCancellationRequested) return;
        _credentialsRejected = true;
        _credentialRetryPending = true;
        _rdpSettings.SavePasswordAfterLogin = null;
        if (_rdpClient != null) _rdpClient.AdvancedSettings5.EnableAutoReconnect = false;
        // Leave the ActiveX event before disposing its transport or opening a window.
        Dispatcher.BeginInvoke(new Action(RetryCredentialsAsync));
    }

    private async void RetryCredentialsAsync()
    {
        try
        {
            if (_credentialPromptCancellation.IsCancellationRequested) return;
            StopRemoteAccessMonitor();
            ParentWindowResize_StopWatch();
            RdpClientDispose();
            Status = ProtocolHostStatus.Disconnected;
            ShowCredentialFailure(UiText.Get("Remote.InvalidCredentials"));
            if (!await IoC.Get<SessionControlService>().RequestRdpCredentialsAsync(_rdpSettings, _credentialPromptCancellation.Token)
                || _credentialPromptCancellation.IsCancellationRequested) return;
            _credentialsRejected = false;
            _logonBlocked = false;
            int width = 0, height = 0;
            if (ParentWindow is TabWindowView tab)
            {
                var size = tab.GetTabContentSize(ColorAndBrushHelper.ColorIsTransparent(_rdpSettings.ColorHex) == true);
                width = (int)size.Width;
                height = (int)size.Height;
            }
            Status = ProtocolHostStatus.NotInit;
            InitRdp(width, height, true);
            if (Status != ProtocolHostStatus.Initialized) return;
            _credentialRetryPending = false;
            GridMessageBox.Visibility = Visibility.Collapsed;
            Conn();
        }
        catch (OperationCanceledException) when (_credentialPromptCancellation.IsCancellationRequested) { }
        catch (Exception ex)
        {
            SimpleLogHelper.Error(ex);
            ShowCredentialFailure(ex.Message);
        }
        finally
        {
            _credentialRetryPending = false;
            if (_credentialPromptCancellation.IsCancellationRequested) _rdpSettings.SavePasswordAfterLogin = null;
        }
    }

    private void ShowCredentialFailure(string message)
    {
        Status = ProtocolHostStatus.Disconnected;
        RdpHost.Visibility = Visibility.Collapsed;
        GridLoading.Visibility = Visibility.Collapsed;
        GridMessageBox.Visibility = Visibility.Visible;
        TbMessageTitle.Visibility = Visibility.Collapsed;
        TbMessage.Visibility = Visibility.Visible;
        TbMessage.Text = message;
        BtnReconn.Visibility = Visibility.Visible;
        ParentWindowSetToWindow();
    }
}
