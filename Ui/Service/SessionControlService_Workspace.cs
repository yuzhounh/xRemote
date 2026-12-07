using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using _1RM.Model.Protocol;
using _1RM.Model.Protocol.Base;
using _1RM.View;
using _1RM.View.Host;
using _1RM.View.Host.ProtocolHosts;
using Shawn.Utils;
using Stylet;

namespace _1RM.Service;

public partial class SessionControlService
{
    private const string WorkspaceRestoreSource = "Workspace restore";
    private static readonly TimeSpan WorkspaceScriptTimeout = TimeSpan.FromSeconds(10);
    private readonly SessionRestoreGate _workspaceRestoreGate = new();
    private readonly ConcurrentDictionary<ProtocolBase, byte> _automaticWorkspaceConnections = new();
    private readonly HashSet<(string Source, string Id)> _workspaceScripts = new();
    private readonly object _workspaceCancellationLock = new();
    private CancellationTokenSource? _workspaceRestoreCancellation;
    private SessionWorkspaceStore? _workspaceStore;
    private SessionWorkspaceStore WorkspaceStore => _workspaceStore ??= new SessionWorkspaceStore(
        Path.Combine(AppPathHelper.Instance.LocalityDirPath, ".session-workspace.json"));
    private volatile bool _restoringWorkspace;
    private volatile bool _workspaceRestoreCancelled;
    private bool _workspaceSaveQueued;

    private List<WorkspaceWindow> ReadOpenWorkspace()
    {
        var result = new List<WorkspaceWindow>();
        foreach (var window in _token2TabWindows.Values.OrderBy(w => w.Token))
        {
            var vm = window.GetViewModel();
            var items = window.OrderedSessionItems();
            var saved = new WorkspaceWindow { Id = window.Token };
            foreach (var item in items.Where(i => !i.Content.ProtocolServer.IsTmpSession()))
            {
                var server = item.Content.ProtocolServer;
                if (ReferenceEquals(item, vm.SelectedItem)) saved.SelectedIndex = saved.Tabs.Count;
                saved.Tabs.Add(item.Content is WorkspacePendingHost pending ? pending.Entry : MakeWorkspaceTab(server));
            }
            if (saved.Tabs.Count > 0) result.Add(saved);
        }
        foreach (var pair in _connectionId2FullScreenWindows)
        {
            var server = pair.Value.Host?.ProtocolServer;
            if (server == null || server.IsTmpSession() || pair.Value.Host?.ParentWindow != pair.Value
                || !_connectionId2Hosts.ContainsKey(pair.Key)) continue;
            result.Add(new WorkspaceWindow { Id = "full:" + pair.Key, Tabs = new()
            {
                MakeWorkspaceTab(server)
            }});
        }
        return result;
    }

    private static WorkspaceTab MakeWorkspaceTab(ProtocolBase profile) => new()
    {
        DataSource = profile.DataSource?.DataSourceName ?? "",
        ServerId = profile.Id,
        DisplayName = profile.DisplayName
    };

    public void QueueWorkspaceSave()
    {
        Execute.OnUIThread(() =>
        {
            if (!_configurationService.General.RestorePreviousSessions || _restoringWorkspace || App.ExitingFlag || _workspaceSaveQueued) return;
            _workspaceSaveQueued = true;
            Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                _workspaceSaveQueued = false;
                if (!_restoringWorkspace && !App.ExitingFlag) SaveWorkspace();
            }));
        });
    }

    public void SaveWorkspace(bool preserveEmpty = false)
    {
        if (!_configurationService.General.RestorePreviousSessions) return;
        if (_restoringWorkspace) { CancelWorkspaceRestore(); return; }
        Execute.OnUIThreadSync(() =>
        {
            try
            {
                var open = ReadOpenWorkspace();
                if (!preserveEmpty || open.Count > 0) WorkspaceStore.Save(open);
            }
            catch (Exception e) { SimpleLogHelper.Error(e); }
        });
    }

    public void PreserveWorkspaceWindow(string token)
    {
        if (!_configurationService.General.RestorePreviousSessions) return;
        if (_restoringWorkspace) { CancelWorkspaceRestore(); return; }
        try
        {
            var open = ReadOpenWorkspace();
            WorkspaceStore.Preserve(open.Where(w => w.Id == token));
            WorkspaceStore.Save(open);
        }
        catch (Exception e) { SimpleLogHelper.Error(e); }
    }

    private void WorkspaceConnectionAdded()
    {
        if (!_restoringWorkspace) _workspaceStore?.NewConnection();
        QueueWorkspaceSave();
    }

    internal void CancelWorkspaceRestore()
    {
        lock (_workspaceCancellationLock)
        {
            if (!_restoringWorkspace) return;
            _workspaceRestoreCancelled = true;
            _workspaceRestoreCancellation?.Cancel();
        }
    }

    private async Task<int?> RunWorkspaceScriptAsync(ProtocolBase profile, CancellationToken cancellation)
    {
        if (cancellation.IsCancellationRequested) return null;
        if (string.IsNullOrWhiteSpace(profile.CommandBeforeConnected)) return 0;
        var key = (profile.DataSource?.DataSourceName ?? "", profile.Id);
        Task<int> execution;
        lock (_workspaceScripts)
        {
            // A timed-out script may still be preparing this connection. Keep one owner until it exits.
            if (!_workspaceScripts.Add(key)) return null;
            execution = Task.Run(profile.RunWorkspaceBeforeConnectScriptAsync, cancellation);
            _ = execution.ContinueWith(_ =>
            {
                lock (_workspaceScripts) _workspaceScripts.Remove(key);
            }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }

        try { return await execution.WaitAsync(WorkspaceScriptTimeout, cancellation).ConfigureAwait(false); }
        catch (TimeoutException) { SimpleLogHelper.Warning("Workspace connection script is still running."); return null; }
        catch (OperationCanceledException) { return null; }
    }

    public async Task OpenWorkspaceAsync(bool startup = false)
    {
        try
        {
            await _workspaceRestoreGate.TryRunAsync(async () =>
            {
                if (App.ExitingFlag) return;
                bool hasSessions = false;
                Execute.OnUIThreadSync(() =>
                {
                    hasSessions = TryActivateWorkspaceWindow();
                });
                if (hasSessions) return;
                if (!_configurationService.General.RestorePreviousSessions)
                {
                    if (!startup) IoC.Get<MainWindowViewModel>().ShowDeviceList();
                    return;
                }
                List<WorkspaceWindow> saved = new();
                Execute.OnUIThreadSync(() => saved = WorkspaceStore.Load());
                if (saved.Count == 0)
                {
                    if (!startup) IoC.Get<MainWindowViewModel>().ShowDeviceList();
                    return;
                }
                Execute.OnUIThreadSync(() => { WorkspaceStore.NewConnection(); WorkspaceStore.Preserve(saved); });
                using var cancellation = new CancellationTokenSource();
                lock (_workspaceCancellationLock)
                {
                    _workspaceRestoreCancelled = false;
                    _workspaceRestoreCancellation = cancellation;
                    _restoringWorkspace = true;
                }
                bool completed = false;
                try
                {
                    completed = await Task.Run(async () =>
                    {
                        foreach (var group in saved)
                        {
                            string token = Guid.NewGuid().ToString();
                            var selected = group.Tabs.ElementAtOrDefault(group.SelectedIndex);
                            TabItemViewModel? restoredSelected = null;
                            foreach (var entry in group.Tabs)
                            {
                                if (App.ExitingFlag || _workspaceRestoreCancelled || !_configurationService.General.RestorePreviousSessions) return false;
                                ProtocolBase? profile = null;
                                bool alreadyOpen = false;
                                Execute.OnUIThreadSync(() =>
                                {
                                    profile = _appData.GetItemById(entry.DataSource, entry.ServerId)?.Server;
                                    alreadyOpen = profile?.IsOnlyOneInstance() == true && HasWorkspaceTab(entry);
                                });
                                if (alreadyOpen) continue;
                                string opened = "";
                                try
                                {
                                    if (profile != null)
                                        opened = await Connect(profile, WorkspaceRestoreSource, token, restoreCancellation: cancellation.Token);
                                }
                                catch (Exception e)
                                {
                                    SimpleLogHelper.Error(e);
                                }
                                if (App.ExitingFlag || _workspaceRestoreCancelled || !_configurationService.General.RestorePreviousSessions) return false;
                                token = string.IsNullOrEmpty(opened) ? AddPendingWorkspaceTab(entry, profile, token) : opened;
                                if (ReferenceEquals(entry, selected)) Execute.OnUIThreadSync(() =>
                                {
                                    if (_token2TabWindows.TryGetValue(token, out var window))
                                        restoredSelected = window.GetViewModel().SelectedItem;
                                });
                            }
                            Execute.OnUIThreadSync(() =>
                            {
                                if (restoredSelected == null || !_token2TabWindows.TryGetValue(token, out var window)) return;
                                var vm = window.GetViewModel();
                                if (vm.Items.Contains(restoredSelected)) vm.SelectedItem = restoredSelected;
                            });
                        }
                        return true;
                    });
                }
                finally
                {
                    lock (_workspaceCancellationLock)
                    {
                        _restoringWorkspace = false;
                        _workspaceRestoreCancellation = null;
                    }
                    if (completed && !_workspaceRestoreCancelled && !App.ExitingFlag)
                    {
                        Execute.OnUIThreadSync(() => WorkspaceStore.NewConnection());
                        QueueWorkspaceSave();
                    }
                    if (!startup && !App.ExitingFlag && !_workspaceRestoreCancelled) Execute.OnUIThreadSync(() =>
                    {
                        if (!TryActivateWorkspaceWindow()) IoC.Get<MainWindowViewModel>().ShowDeviceList();
                    });
                }
            });
        }
        catch (Exception e) { SimpleLogHelper.Error(e); }
    }

    private bool TryActivateWorkspaceWindow()
    {
        var windows = _token2TabWindows.Values
            .Where(w => !w.IsClosing && !w.IsClosed && w.GetViewModel().Items.Count > 0)
            .Cast<Window>()
            .Concat(_connectionId2Hosts.Values.Select(h => h.ParentWindow).OfType<FullScreenWindowView>())
            .Distinct().ToList();
        var window = windows.FirstOrDefault(w => ReferenceEquals(w, _lastWorkspaceWindow))
            ?? windows.OfType<TabWindowView>().FirstOrDefault(w => w.Token == _lastTabToken)
            ?? windows.LastOrDefault();
        if (window == null) return false;
        if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
        window.Show();
        window.Activate();
        _lastWorkspaceWindow = window;
        return true;
    }

    private bool HasWorkspaceTab(WorkspaceTab entry) => _connectionId2Hosts.Values.Any(host =>
        host is WorkspacePendingHost pending ? pending.Entry.Matches(entry) :
            host.ProtocolServer.Id == entry.ServerId && (host.ProtocolServer.DataSource?.DataSourceName ?? "") == entry.DataSource);

    private string AddPendingWorkspaceTab(WorkspaceTab entry, ProtocolBase? profile, string token)
    {
        Execute.OnUIThreadSync(() =>
        {
            if (App.ExitingFlag || _workspaceRestoreCancelled || !_configurationService.General.RestorePreviousSessions
                || profile?.IsOnlyOneInstance() == true && HasWorkspaceTab(entry)) return;
            var window = GetOrCreateTabWindow(token.Length > 0 ? token : Guid.NewGuid().ToString());
            token = window.Token;
            var placeholder = new Dummy
            {
                Id = Guid.NewGuid().ToString("N"),
                DisplayName = profile?.DisplayName ?? (string.IsNullOrWhiteSpace(entry.DisplayName) ? UiText.Get("Workspace.UnavailableProfile") : entry.DisplayName),
                ColorHex = profile?.ColorHex ?? "",
                IconBase64 = profile?.IconBase64 ?? ""
            };
            var host = new WorkspacePendingHost(placeholder, entry, profile == null, RetryWorkspaceTabAsync);
            host.OnClosed += OnRequestCloseConnection;
            _connectionId2Hosts.TryAdd(host.ConnectionId, host);
            window.GetViewModel().AddItem(new TabItemViewModel(host, placeholder.DisplayName));
            window.Show();
        });
        return token;
    }

    private async Task RetryWorkspaceTabAsync(WorkspacePendingHost pending)
    {
        var profile = _appData.GetItemById(pending.Entry.DataSource, pending.Entry.ServerId)?.Server;
        pending.SetProfileUnavailable(profile == null);
        if (profile == null || pending.ParentWindow is not TabWindowView window) return;
        try
        {
            await Task.Run(() => Connect(profile, "Workspace retry", window.Token, retrying: pending));
        }
        catch (Exception e) { SimpleLogHelper.Error(e); }
        finally { QueueWorkspaceSave(); }
    }
}
