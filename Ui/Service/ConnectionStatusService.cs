using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using _1RM.Model;
using _1RM.Model.Protocol.Base;
using _1RM.Utils;
using _1RM.View;
using Shawn.Utils;
using Stylet;

namespace _1RM.Service;

/// <summary>Checks reachability and optional authenticated management status; never creates an RDP session.</summary>
public sealed class ConnectionStatusService : IDisposable
{
    private readonly GlobalData _data;
    private readonly CancellationTokenSource _stop = new();
    private Timer? _timer;
    private Timer? _informationTimer;
    private readonly RefreshQueue _reachabilityRefresh = new();
    private readonly RefreshQueue _managementRefresh = new();
    private int _refreshingInformation;
    // Set when a periodic tick was skipped because the main window was hidden or minimized.
    private volatile bool _stale;
    private readonly Dictionary<string, Task<XRemote.Control.ControlStatus?>> _remoteRequests = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, DateTimeOffset> _informationRetryAfter = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, bool> _endpointReachable = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, bool> _managementReachable = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, byte> _informationOutageLogged = new(StringComparer.OrdinalIgnoreCase);

    public ConnectionStatusService(GlobalData data) => _data = data;

    public void Start()
    {
        if (_timer != null) return;
        _data.OnReloadAll += RequestRefresh;
        _data.OnReloadAll += RequestInformationRefresh;
        Execute.OnUIThread(() => { if (Application.Current != null) Application.Current.Activated += OnApplicationActivated; });
        _timer = new Timer(_ => _ = RunPeriodicAsync(RequestRefresh), null, TimeSpan.Zero, TimeSpan.FromSeconds(30));
        _informationTimer = new Timer(_ => _ = RunPeriodicAsync(RequestInformationRefresh), null, TimeSpan.FromSeconds(5), TimeSpan.FromMinutes(1));
    }

    // Status is only displayed in the main window; while it is hidden to the tray or minimized, skip the
    // network probes and catch up as soon as the application is activated again.
    private async Task RunPeriodicAsync(Action refresh)
    {
        if (_stop.IsCancellationRequested) return;
        var shown = true;
        try
        {
            await Execute.OnUIThreadAsync(() => shown = Application.Current?.Windows.OfType<MainWindowView>()
                .Any(w => w.IsVisible && w.WindowState != WindowState.Minimized) ?? true);
        }
        catch { shown = true; }
        if (shown) refresh();
        else _stale = true;
    }

    private void OnApplicationActivated(object? sender, EventArgs e)
    {
        if (!_stale) return;
        _stale = false;
        RequestRefresh();
        RequestInformationRefresh();
    }

    public void RequestRefresh()
    {
        if (!_stop.IsCancellationRequested) _ = RefreshAsync();
    }

    // Both the main poller and detail buttons share each in-flight remote-status request.
    private Task<XRemote.Control.ControlStatus?> ReadRemoteStatusAsync(string address)
    {
        lock (_remoteRequests)
        {
            if (_remoteRequests.TryGetValue(address, out var pending)) return pending;
            var completion = new TaskCompletionSource<XRemote.Control.ControlStatus?>(TaskCreationOptions.RunContinuationsAsynchronously);
            _remoteRequests[address] = completion.Task;
            _ = CompleteRemoteStatusAsync(address, completion);
            return completion.Task;
        }
    }
    private async Task CompleteRemoteStatusAsync(string address, TaskCompletionSource<XRemote.Control.ControlStatus?> completion)
    {
        XRemote.Control.ControlStatus? status = null;
        var paired = false;
        try
        {
            paired = DeviceControlClient.Find(address) != null;
            if (paired)
                status = await DeviceControlClient.Status(address, false, _stop.Token).ConfigureAwait(false);
        }
        catch { /* An unavailable management service means unknown usage, never idle. */ }
        finally
        {
            if (paired)
            {
                _managementReachable[address] = status != null;
                if (status != null) _informationRetryAfter.TryRemove(address, out _);
            }
            lock (_remoteRequests) _remoteRequests.Remove(address);
            completion.TrySetResult(status);
        }
    }
    internal async Task RefreshDeviceAsync(ProtocolBaseViewModel row)
    {
        if (_stop.IsCancellationRequested || row.Server is not _1RM.Model.Protocol.RDP endpoint) return;
        var address = endpoint.Address;
        var status = await ReadRemoteStatusAsync(address).ConfigureAwait(false);
        await Execute.OnUIThreadAsync(() =>
        {
            if (_data.VmItemList.Contains(row) && ReferenceEquals(row.Server, endpoint) && endpoint.Address == address)
                row.SetRemoteSessionStatus(status);
        });
    }
    private void RequestInformationRefresh()
    {
        if (!_stop.IsCancellationRequested) _ = RefreshInformationAsync();
    }
    private async Task RefreshInformationAsync()
    {
        if (Interlocked.Exchange(ref _refreshingInformation, 1) != 0) return;
        try
        {
            var addresses = Array.Empty<string>();
            await Execute.OnUIThreadAsync(() => addresses = _data.VmItemList
                .Select(row => (row.Server as ProtocolBaseWithAddressPort)?.Address)
                .Where(address => !string.IsNullOrWhiteSpace(address)).Select(address => address!)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
            // Inventory collection is separate from the 30-second status poll and uses one worker.
            foreach (var address in addresses)
            {
                if (_stop.IsCancellationRequested) return;
                if (_managementReachable.TryGetValue(address, out var mgmtUp))
                {
                    if (!mgmtUp) continue;
                }
                else if (_endpointReachable.TryGetValue(address, out var endpointUp) && !endpointUp)
                {
                    continue;
                }
                if (_informationRetryAfter.TryGetValue(address, out var retry) && DateTimeOffset.UtcNow < retry) continue;
                try
                {
                    if (DeviceControlClient.Find(address) == null) continue;
                    await DeviceInformationCache.Read(address, false, false, _stop.Token).ConfigureAwait(false);
                    await DeviceInformationCache.Read(address, true, false, _stop.Token).ConfigureAwait(false);
                    _informationRetryAfter.TryRemove(address, out _);
                    _informationOutageLogged.TryRemove(address, out _);
                }
                catch (OperationCanceledException) when (_stop.IsCancellationRequested) { return; }
                catch (Exception ex)
                {
                    _informationRetryAfter[address] = DateTimeOffset.UtcNow.AddMinutes(5);
                    if (_informationOutageLogged.TryAdd(address, 0))
                        SimpleLogHelper.Warning($"Device information refresh deferred ({address}): {ex.Message}");
                }
            }
        }
        catch (Exception ex) { if (!_stop.IsCancellationRequested) SimpleLogHelper.Error(ex); }
        finally { Interlocked.Exchange(ref _refreshingInformation, 0); }
    }

    internal static async Task<bool?> ProbeAsync(string address, int port, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(3));
        var result = await TcpHelper.TestConnectionAsync(address, port, timeout.Token, 3500).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        return result;
    }

    private sealed record EndpointRow(ProtocolBaseViewModel Row, ProtocolBaseWithAddressPort Endpoint, string Address, string PortText)
    {
        public int Port { get; } = int.TryParse(PortText, out var port) && port is > 0 and <= 65535 ? port : 0;
        public bool IsValid => Port != 0 && !string.IsNullOrWhiteSpace(Address);
    }

    private bool IsCurrent(EndpointRow entry) => !_stop.IsCancellationRequested
        && _data.VmItemList.Contains(entry.Row) && ReferenceEquals(entry.Row.Server, entry.Endpoint)
        && entry.Endpoint.Address == entry.Address && entry.Endpoint.Port == entry.PortText;

    private sealed class RefreshQueue
    {
        public bool Running;
        public bool Pending;
    }

    private Task RefreshAsync() => Task.WhenAll(
        RunRefreshAsync(_reachabilityRefresh, RefreshReachabilityAsync),
        RunRefreshAsync(_managementRefresh, RefreshManagementAsync));

    private async Task RunRefreshAsync(RefreshQueue queue, Func<Task> refresh)
    {
        lock (queue)
        {
            if (_stop.IsCancellationRequested) return;
            if (queue.Running)
            {
                queue.Pending = true;
                return;
            }
            queue.Running = true;
        }

        while (true)
        {
            try { await refresh().ConfigureAwait(false); }
            catch (OperationCanceledException) { }
            catch (Exception ex) { if (!_stop.IsCancellationRequested) SimpleLogHelper.Error(ex); }

            lock (queue)
            {
                if (!queue.Pending || _stop.IsCancellationRequested)
                {
                    queue.Running = false;
                    queue.Pending = false;
                    return;
                }
                queue.Pending = false;
            }
        }
    }

    private async Task<EndpointRow[]> SnapshotEndpointsAsync()
    {
        var rows = Array.Empty<EndpointRow>();
        await Execute.OnUIThreadAsync(() => rows = _data.VmItemList.Select(row =>
            row.Server is ProtocolBaseWithAddressPort endpoint
                ? new EndpointRow(row, endpoint, endpoint.Address, endpoint.Port) : null).OfType<EndpointRow>().ToArray());
        return rows;
    }

    private async Task RefreshReachabilityAsync()
    {
        var token = _stop.Token;
        var rows = await SnapshotEndpointsAsync().ConfigureAwait(false);
        using var slots = new SemaphoreSlim(4);
        var probes = new EndpointProbeBatch(ProbeAsync, token);
        var reached = new ConcurrentDictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        async Task UpdateEndpointAsync(EndpointRow entry)
        {
            if (!entry.IsValid)
            {
                await Execute.OnUIThreadAsync(() =>
                {
                    if (!IsCurrent(entry)) return;
                    entry.Row.SetConnectionStatus(false, "Shell.MissingEndpoint");
                    entry.Row.SetRemoteSessionStatus(null);
                });
                return;
            }
            await slots.WaitAsync(token).ConfigureAwait(false);
            try
            {
                var (reachable, latency, observedAt) = await probes.GetAsync(entry.Address, entry.Port).ConfigureAwait(false);
                reached.AddOrUpdate(entry.Address, reachable == true, (_, any) => any || reachable == true);
                var hintKey = reachable switch
                {
                    true => "Shell.ReachableHint",
                    false => "Shell.UnreachableHint",
                    null => "Shell.PortProbeTimeoutHint"
                };
                await Execute.OnUIThreadAsync(() =>
                {
                    if (IsCurrent(entry))
                        entry.Row.SetConnectionStatus(reachable == true, hintKey, entry.Address, entry.Port,
                            latency, observedAt, entry.Endpoint.ProtocolDisplayName);
                });
            }
            finally { slots.Release(); }
        }

        await Task.WhenAll(rows.Select(UpdateEndpointAsync)).ConfigureAwait(false);
        foreach (var pair in reached)
        {
            _endpointReachable[pair.Key] = pair.Value;
            if (pair.Value) _informationRetryAfter.TryRemove(pair.Key, out _);
        }
    }

    private async Task RefreshManagementAsync()
    {
        var token = _stop.Token;
        var rows = await SnapshotEndpointsAsync().ConfigureAwait(false);
        using var slots = new SemaphoreSlim(4);

        async Task UpdateDeviceAsync(IGrouping<string, EndpointRow> device)
        {
            await slots.WaitAsync(token).ConfigureAwait(false);
            try
            {
                var status = await ReadRemoteStatusAsync(device.Key).ConfigureAwait(false);
                await Execute.OnUIThreadAsync(() =>
                {
                    foreach (var entry in device)
                        if (IsCurrent(entry)) entry.Row.SetRemoteSessionStatus(status);
                });
            }
            finally { slots.Release(); }
        }

        var managed = rows.Where(entry => entry.IsValid && entry.Endpoint is _1RM.Model.Protocol.RDP)
            .GroupBy(entry => entry.Address, StringComparer.OrdinalIgnoreCase);
        await Task.WhenAll(managed.Select(UpdateDeviceAsync)).ConfigureAwait(false);
    }

    public void Dispose()
    {
        _data.OnReloadAll -= RequestRefresh;
        _data.OnReloadAll -= RequestInformationRefresh;
        try { Execute.OnUIThread(() => { if (Application.Current != null) Application.Current.Activated -= OnApplicationActivated; }); }
        catch { /* application already shutting down */ }
        _timer?.Dispose();
        _informationTimer?.Dispose();
        _informationTimer = null;
        _timer = null;
        _stop.Cancel();
    }
}
