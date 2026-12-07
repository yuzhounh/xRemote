using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Collections.Generic;
using _1RM.Model.Protocol;
using _1RM.Model.Protocol.Base;
using _1RM.Model.ProtocolRunner;
using _1RM.Model.ProtocolRunner.Default;
using _1RM.Service.Locality;
using _1RM.Utils;
using _1RM.Utils.Tracing;
using _1RM.View;
using _1RM.View.Editor;
using _1RM.View.Host;
using _1RM.View.Host.ProtocolHosts;
using _1RM.View.Utils;
using Shawn.Utils;
using Shawn.Utils.Wpf;
using Shawn.Utils.Wpf.Controls;
using _1RM.Utils.RdpFile;
using Stylet;

namespace _1RM.Service
{
    public partial class SessionControlService
    {
        #region Open Via Different
        private static readonly Dictionary<string, Process> MstscSessions = new();
        private static void ConnectRdpByMstsc(in RDP rdp)
        {
            if (!rdp.IsOnlyOneInstance()) { ConnectRdpByMstscCore(rdp); return; }
            lock (MstscSessions)
            {
                var key = rdp.BuildConnectionId();
                if (MstscSessions.TryGetValue(key, out var existing))
                {
                    if (!existing.HasExited)
                    {
                        existing.Refresh();
                        if (existing.MainWindowHandle != IntPtr.Zero)
                        {
                            existing.MainWindowHandle.ShowWindowEx(WindowExtensions.ShowWindowStyles.SW_RESTORE);
                            WindowExtensions.SetForegroundWindow(existing.MainWindowHandle);
                        }
                        return;
                    }
                    MstscSessions.Remove(key);
                    existing.Dispose();
                }
                ConnectRdpByMstscCore(rdp);
            }
        }

        private static void ConnectRdpByMstscCore(in RDP rdp)
        {
            var tmp = Path.GetTempPath();
            var rdpFileName = $"{rdp.DisplayName}_{rdp.Port}_{MD5Helper.GetMd5Hash16BitString(rdp.UserName)}";
            var invalid = new string(Path.GetInvalidFileNameChars()) +
                          new string(Path.GetInvalidPathChars());
            rdpFileName = invalid.Aggregate(rdpFileName, (current, c) => current.Replace(c.ToString(), ""));
            var rdpFile = Path.Combine(tmp, rdpFileName + ".rdp");
            var text = rdp.ToRdpConfig().ToString();

            // write a .rdp file for mstsc.exe
            if (RetryHelper.Try(() =>
                {
                    File.WriteAllText(rdpFile, text);
                }, actionOnError: exception => UnifyTracing.Error(exception)))
            {
                try { RdpFileSigner.SignIfConfigured(rdp, rdpFile); }
                catch (Exception e)
                {
                    UnifyTracing.Error(e);
                    MessageBoxHelper.ErrorAlert("RDP signing failed: " + e.Message);
                    return;
                }
                // delete tmp rdp file, ETA 30s
                Task.Factory.StartNew(() =>
                {
                    try
                    {
                        Thread.Sleep(1000 * 30);
                        if (File.Exists(rdpFile))
                            File.Delete(rdpFile);
                    }
                    catch (Exception e)
                    {
                        SimpleLogHelper.Error(e);
                    }
                });

                try
                {
                    string admin = rdp.IsAdministrativePurposes == true ? " /admin " : "";
                    var p = new Process
                    {
                        StartInfo =
                        {
                            FileName = "mstsc.exe",
                            Arguments = $"{admin} \"" + rdpFile + "\""
                        },
                    };
                    var protocol = rdp;
                    AddUnHostingWatch(p, protocol);
                    p.EnableRaisingEvents = true;
                    p.Start();
                    MstscSessions[rdp.BuildConnectionId()] = p;
                }
                catch (Exception e)
                {
                    UnifyTracing.Error(e);
                    MessageBoxHelper.ErrorAlert(UiText.Get("Shell.MstscFailed", e.Message));
                }
            }
        }

        private static void ConnectRemoteApp(in RdpApp remoteApp)
        {
            var tmp = Path.GetTempPath();
            var rdpFileName = $"{remoteApp.DisplayName}_{remoteApp.Port}_{remoteApp.UserName}";
            var invalid = new string(Path.GetInvalidFileNameChars()) + new string(Path.GetInvalidPathChars());
            rdpFileName = invalid.Aggregate(rdpFileName, (current, c) => current.Replace(c.ToString(), ""));
            var rdpFile = Path.Combine(tmp, rdpFileName + ".rdp");

            // write a .rdp file for mstsc.exet.Replace(c.ToString(), ""));
            var text = remoteApp.ToRdpConfig().ToString();
            // write a .rdp file for mstsc.exe
            if (RetryHelper.Try(() =>
            {
                File.WriteAllText(rdpFile, text);
            }, actionOnError: exception => UnifyTracing.Error(exception)))
            {
                var p = new Process
                {
                    StartInfo =
                    {
                        FileName = "cmd.exe",
                        UseShellExecute = false,
                        RedirectStandardInput = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        CreateNoWindow = true
                    }
                };
                var protocol = remoteApp;
                AddUnHostingWatch(p, protocol);
                p.Start();
                p.StandardInput.WriteLine($"mstsc \"" + rdpFile + "\"");
                p.StandardInput.WriteLine("exit");

                // delete tmp rdp file, ETA 10s
                var t = new Task(async () =>
                {
                    try
                    {
                        await Task.Delay(1000 * 10);
                        if (File.Exists(rdpFile))
                            File.Delete(rdpFile);
                    }
                    catch (Exception e)
                    {
                        SimpleLogHelper.Error(e);
                    }
                });
                t.Start();
            }
        }

        private void ConnectWithFullScreen(in ProtocolBase server, in Runner runner)
        {
            // fullscreen normally
            var host = runner.GetHost(server);
            if (host == null)
                return;

            lock (_dictLock)
            {
                Debug.Assert(!_connectionId2Hosts.ContainsKey(host.ConnectionId));
                _connectionId2Hosts.TryAdd(host.ConnectionId, host);
            }
            host.OnClosed += OnRequestCloseConnection;
            host.OnFullScreen2Window += this.MoveSessionToTabWindow;
            this.MoveSessionToFullScreen(host.ConnectionId);
            host.Conn();
            WorkspaceConnectionAdded();
            SimpleLogHelper.Debug($@"Start Conn: {server.DisplayName}({server.GetHashCode()}) by host({host.GetHashCode()}) with full");
        }

        private string ConnectWithTab(in ProtocolBase protocolIn, in Runner runnerIn, string assignTabToken, WorkspacePendingHost? retrying)
        {
            string openedToken = "";
            ProtocolBase protocol = protocolIn;
            Runner runner = runnerIn;
            Execute.OnUIThreadSync(() =>
            {
                lock (_dictLock)
                {
                    if (retrying != null)
                    {
                        if (App.ExitingFlag || !_connectionId2Hosts.ContainsKey(retrying.ConnectionId)
                            || retrying.ParentWindow is not TabWindowView parent) return;
                        assignTabToken = parent.Token;
                    }
                    if (protocol.AlwaysOpenInNewTabWindow == true && string.IsNullOrEmpty(assignTabToken))
                    {
                        assignTabToken = DateTime.Now.Ticks.ToString();
                    }
                    var tab = this.GetOrCreateTabWindow(assignTabToken);
                    if (tab == null) return;
                    if (tab.IsClosing) return;
                    tab.Show();
                    tab.ShowInTaskbar = true;

                    var host = runner.GetHost(protocol, tab);
                    // get display area size for host
                    Debug.Assert(!_connectionId2Hosts.ContainsKey(host.ConnectionId));
                    host.OnClosed += OnRequestCloseConnection;
                    host.OnFullScreen2Window += this.MoveSessionToTabWindow;
                    var vm = tab.GetViewModel();
                    var item = new TabItemViewModel(host, protocol.DisplayName);
                    try
                    {
                        vm.AddItem(item);
                        _connectionId2Hosts.TryAdd(host.ConnectionId, host);
                        host.Conn();
                    }
                    catch
                    {
                        if (_connectionId2Hosts.TryGetValue(host.ConnectionId, out var registered) && ReferenceEquals(registered, host))
                            _connectionId2Hosts.TryRemove(host.ConnectionId, out _);
                        host.OnClosed -= OnRequestCloseConnection;
                        host.OnFullScreen2Window -= this.MoveSessionToTabWindow;
                        try { vm.TryRemoveItem(host.ConnectionId); }
                        catch (Exception cleanupError) { SimpleLogHelper.Error(cleanupError); }
                        try { host.Close(); }
                        catch (Exception cleanupError) { SimpleLogHelper.Error(cleanupError); }
                        throw;
                    }
                    if (retrying == null) WorkspaceConnectionAdded();
                    if (retrying != null)
                    {
                        _connectionId2Hosts.TryRemove(retrying.ConnectionId, out _);
                        retrying.OnClosed -= OnRequestCloseConnection;
                        vm.TryRemoveItem(retrying.ConnectionId);
                        vm.SelectedItem = item;
                    }
                    tab.WindowState = tab.WindowState == WindowState.Minimized ? WindowState.Normal : tab.WindowState;
                    tab.Activate();
                    openedToken = tab.Token;
                }
            });
            return openedToken;
        }
        #endregion

        private async Task<string> Connect(ProtocolBase protocol, string fromView, string assignTabToken = "", string assignRunnerName = "", string assignCredentialName = "",
            WorkspacePendingHost? retrying = null, CancellationToken restoreCancellation = default)
        {
            bool restoring = fromView == WorkspaceRestoreSource;
            var protocolClone = protocol.Clone();
            Runner? restoreRunner = null;
            if (restoring)
            {
                if (restoreCancellation.IsCancellationRequested || App.ExitingFlag || !_configurationService.General.RestorePreviousSessions
                    || protocolClone is RdpApp or LocalApp { RunWithHosting: false }
                    || protocolClone is RDP rdpProfile && rdpProfile.IsNeedRunWithMstsc())
                    return "";
                restoreRunner = RunnerHelper.GetRunner(IoC.Get<ProtocolConfigurationService>(), protocolClone, protocolClone.Protocol, assignRunnerName);
                if (restoreRunner.IsRunWithoutHosting()) return "";
            }

            #region prepare

            //// trace source view
            //if (string.IsNullOrEmpty(fromView) == false)
            //    MsAppCenterHelper.TraceSessionOpen(protocol.Protocol, fromView);

            // connect count save to config
            _configurationService.Engagement.ConnectCount++;
            _configurationService.Save();


            // update the last conn time
            {
                var vmServer = _appData.GetItemById(protocol.DataSource?.DataSourceName ?? "", protocol.Id);
                vmServer?.ConnectTimeAddOrUpdate();
                if (IoC.Get<ConfigurationService>().General.ShowRecentlySessionInTray)
                    IoC.Get<TaskTrayService>().ReloadTaskTrayContextMenu();
            }

            protocolClone.DecryptToConnectLevel();
            protocolClone.GenerateSessionId();


            // apply alternate credential
            {
                if (protocolClone is ProtocolBaseWithAddressPort p)
                {
                    var c = await GetCredential(p, assignCredentialName, interactive: !restoring);
                    if (c == null)
                    {
                        return "";
                    }

                    p.SetCredential(c, true);
                    p.DisplayName = c.Name;
                }
            }



            // Apply the same first-use prompt / remembered-password policy to all RDP profiles.
            if (protocolClone is RDP managedRdp)
                LocalRdpPasswordStore.PrepareForConnect(managedRdp);

            // check if it needs password
            if (protocolClone is ProtocolBaseWithAddressPortUserPwd { AskPasswordWhenConnect: true } pb)
            {
                if (restoring) return "";
                bool flag = false;
                var pwdDlg = new PasswordPopupDialogViewModel(protocolClone is SSH or SFTP,
                    protocolClone is RDP promptRdp && !protocolClone.IsTmpSession()
                    && !promptRdp.IsNeedRunWithMstsc()
                    && (promptRdp.IsThisTimeConnWithFullScreen()
                        || RunnerHelper.GetRunner(IoC.Get<ProtocolConfigurationService>(), promptRdp,
                            promptRdp.Protocol, assignRunnerName) is InternalDefaultRunner))
                {
                    Title = $"[{pb.ProtocolDisplayName}]({pb.DisplayName}) -> {pb.Address}:{pb.Port}",
                    UserName = pb.UserName
                };
                if (pb.UsePrivateKeyForConnect == true)
                {
                    pwdDlg.CanUsePrivateKeyForConnect = true;
                    pwdDlg.UsePrivateKeyForConnect = true;
                    pwdDlg.PrivateKey = pb.PrivateKey;
                }
                else
                {
                    pwdDlg.UsePrivateKeyForConnect = false;
                    pwdDlg.Password = pb is RDP ? "" : pb.Password;
                }
                if (pwdDlg.CanRememberInfo) pwdDlg.IsRememberInfo = true;

                Execute.OnUIThreadSync(() =>
                {
                    MaskLayerController.ShowWindowWithMask(pwdDlg);
                });

                if (await pwdDlg.WaitDialogResult() == true)
                {
                    flag = true;
                    pb.UserName = pwdDlg.UserName;
                    if (pwdDlg.UsePrivateKeyForConnect)
                    {
                        pb.UsePrivateKeyForConnect = true;
                        pb.Password = "";
                        pb.PrivateKey = pwdDlg.PrivateKey;
                    }
                    else
                    {
                        pb.UsePrivateKeyForConnect = false;
                        pb.PrivateKey = "";
                        pb.Password = pwdDlg.Password;
                    }
                    if (pb is RDP rememberRdp && pwdDlg.CanRememberInfo && pwdDlg.IsRememberInfo
                        && !string.IsNullOrEmpty(pwdDlg.Password))
                    {
                        var passwordToRemember = pwdDlg.Password;
                        RememberRdpPasswordAfterLogin(rememberRdp, protocol, passwordToRemember);
                    }
                    pwdDlg.PrivateKey = "";
                    pwdDlg.Password = "";
                }
                else
                {
                    pwdDlg.Password = "";
                }


                if (flag == false)
                {
                    return "";
                }
            }

            #endregion


            // if is OnlyOneInstance server, and it is connected now, activate it and return.
            if (restoring && (restoreCancellation.IsCancellationRequested || App.ExitingFlag
                || !_configurationService.General.RestorePreviousSessions)) return "";
            if (retrying != null && (App.ExitingFlag || !_connectionId2Hosts.ContainsKey(retrying.ConnectionId))) return "";
            if (this.ActivateOrReConnIfServerSessionIsOpened(protocolClone))
            {
                if (retrying != null) CloseProtocolHostAsync(retrying.ConnectionId);
                return "";
            }


            // run script before connected
            {
                int? code = restoring || retrying != null
                    ? await RunWorkspaceScriptAsync(protocolClone, restoreCancellation)
                    : protocolClone.RunScriptBeforeConnect();
                if (0 != code)
                {
                    if (!restoring && code.HasValue) MessageBoxHelper.ErrorAlert(UiText.Get("Shell.ScriptExit", code.Value));
                    return "";
                }
            }
            if (restoring && (restoreCancellation.IsCancellationRequested || App.ExitingFlag
                || !_configurationService.General.RestorePreviousSessions)) return "";

            // dispatch for specified protocol
            if (protocolClone is RdpApp rdpApp)
            {
                if (restoring) return "";
                ConnectRemoteApp(rdpApp);
                return "";
            }
            else if (protocolClone is RDP rdp)
            {
                if (rdp.IsNeedRunWithMstsc())
                {
                    if (restoring) return "";
                    ConnectRdpByMstsc(rdp);
                    return "";
                }
                // rdp full screen
                if (!restoring && protocolClone.IsThisTimeConnWithFullScreen())
                {
                    this.ConnectWithFullScreen(protocolClone, new InternalDefaultRunner(RDP.ProtocolName));
                    return "";
                }
            }
            else if (!restoring && protocolClone is SSH { OpenSftpOnConnected: true } ssh)
            {
                // open SFTP when SSH is connected.
                var tmpRunner = RunnerHelper.GetRunner(IoC.Get<ProtocolConfigurationService>(), protocolClone, SFTP.ProtocolName);
                var sftp = new SFTP
                {
                    ColorHex = ssh.ColorHex,
                    IconBase64 = ssh.IconBase64,
                    DisplayName = ssh.DisplayName + " (SFTP)",
                    Address = ssh.Address,
                    Port = ssh.Port,
                    UserName = ssh.UserName,
                    Password = ssh.Password,
                    PrivateKey = ssh.PrivateKey
                };
                assignTabToken = await Connect(sftp, fromView, assignTabToken, tmpRunner.Name, assignCredentialName);
            }
            else if (protocolClone is LocalApp { RunWithHosting: false } localApp)
            {
                if (restoring) return "";
                var tmp = WinCmdRunner.CheckFileExistsAndFullName(localApp.GetExePath());
                if (tmp.Item1)
                {
                    var process = Process.Start(tmp.Item2, localApp.GetArguments(false));
                    AddUnHostingWatch(process, localApp);
                }
                return "";
            }


            string tabToken = "";
            var s = IoC.Get<ProtocolConfigurationService>();
            var runner = restoreRunner ?? RunnerHelper.GetRunner(s, protocolClone, protocolClone.Protocol, assignRunnerName);
            if (runner.IsRunWithoutHosting())
            {
                if (restoring) return "";
                runner.RunWithoutHosting(protocolClone);
            }
            else
            {
                if (restoring && protocolClone is RDP)
                    _automaticWorkspaceConnections.TryAdd(protocolClone, 0);
                try { tabToken = ConnectWithTab(protocolClone, runner, assignTabToken, retrying); }
                finally
                {
                    if (tabToken.Length == 0) _automaticWorkspaceConnections.TryRemove(protocolClone, out _);
                }
            }
            return tabToken;
        }
    }
}
