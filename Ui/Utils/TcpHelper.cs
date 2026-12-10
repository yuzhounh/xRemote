using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Shawn.Utils;
using System.Net.NetworkInformation;

namespace _1RM.Utils
{
    public static class TcpHelper
    {
        public static (bool, IPAddress?) IsIPv6(string address)
        {
            if (IPAddress.TryParse(address, out var ipAddress))
            {
                return (ipAddress.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6, ipAddress);
            }
            return (false, null);
        }

        // Proxy fake-IP DNS answers with addresses from the 198.18.0.0/15 benchmarking range.
        private static readonly IPAddress FakeIpNetwork = IPAddress.Parse("198.18.0.0");
        private static readonly object OnLinkCacheLock = new();
        private static (IPAddress Address, int PrefixLength)[] _cachedOnLinkAddresses = Array.Empty<(IPAddress, int)>();
        private static long _onLinkCacheExpiresAt;

        private static (IPAddress Address, int PrefixLength)[] GetOnLinkAddresses()
        {
            var now = Environment.TickCount64;
            lock (OnLinkCacheLock)
            {
                if (now < _onLinkCacheExpiresAt) return _cachedOnLinkAddresses;
                var addresses = NetworkInterface.GetAllNetworkInterfaces()
                    .Where(n => n.OperationalStatus == OperationalStatus.Up)
                    .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                    .Select(u => (u.Address, u.PrefixLength))
                    .ToArray();
                _cachedOnLinkAddresses = addresses;
                _onLinkCacheExpiresAt = now + 5000;
                return addresses;
            }
        }

        // RDP X.224 Connection Request (SSL|HYBRID): it only negotiates security and never creates a session.
        private static readonly byte[] RdpConnectionRequest =
        {
            0x03, 0x00, 0x00, 0x13, 0x0E, 0xE0, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01, 0x00, 0x08, 0x00, 0x03, 0x00, 0x00, 0x00
        };

        private static bool IsInPrefix(IPAddress address, IPAddress network, int prefixLength)
        {
            var a = address.GetAddressBytes();
            var n = network.GetAddressBytes();
            if (a.Length != n.Length || prefixLength <= 0 || prefixLength > a.Length * 8) return false;
            var full = prefixLength / 8;
            for (var i = 0; i < full; i++)
                if (a[i] != n[i]) return false;
            var rest = prefixLength % 8;
            return rest == 0 || a[full] >> (8 - rest) == n[full] >> (8 - rest);
        }

        /// <summary>
        /// true if a local TUN proxy (e.g. Clash/mihomo) rather than the target completed the handshake: the target is on
        /// a directly attached subnet but the socket left through another interface, or the target is a fake-IP address.
        /// </summary>
        internal static bool IsAcceptedByLocalProxy(Socket socket)
        {
            if (socket.LocalEndPoint is not IPEndPoint local || socket.RemoteEndPoint is not IPEndPoint remote) return false;
            var target = remote.Address.IsIPv4MappedToIPv6 ? remote.Address.MapToIPv4() : remote.Address;
            var source = local.Address.IsIPv4MappedToIPv6 ? local.Address.MapToIPv4() : local.Address;
            if (IPAddress.IsLoopback(target)) return false;
            if (IsInPrefix(target, FakeIpNetwork, 15)) return true;
            var onLinkSources = GetOnLinkAddresses()
                .Where(u => u.Address.AddressFamily == target.AddressFamily && IsInPrefix(target, u.Address, u.PrefixLength))
                .Select(u => u.Address)
                .ToList();
            return onLinkSources.Count > 0 && !onLinkSources.Contains(source);
        }

        /// <summary>
        /// Behind a local proxy only a reply proves the target is up.
        /// return true if the target answered, false if the proxy closed the connection, null if nothing arrived in time.
        /// </summary>
        private static async Task<bool?> WaitForTargetReplyAsync(Socket socket, int timeOutMillisecond, CancellationToken cancellationToken)
        {
            var watch = Stopwatch.StartNew();
            var requestSent = false;
            while (watch.ElapsedMilliseconds < timeOutMillisecond)
            {
                await Task.Delay(30, cancellationToken);
                // Readable with nothing to read means the connection was closed.
                if (socket.Poll(0, SelectMode.SelectRead)) return socket.Available > 0;
                // SSH, VNC, FTP and Telnet servers speak first; anything else is asked as an RDP client would.
                if (!requestSent && watch.ElapsedMilliseconds >= Math.Min(300, timeOutMillisecond / 3))
                {
                    socket.Send(RdpConnectionRequest);
                    requestSent = true;
                }
            }
            return null;
        }

        /// <summary>
        /// return true if connected, false if not connected, null if timeout or cancelled.
        /// </summary>
        public static async Task<bool?> TestConnectionAsync(string address, int port, CancellationToken? cancellationToken = null, int timeOutMillisecond = 0)
        {
            var (isIPv6, iPv6) = IsIPv6(address);
            using var client = isIPv6 ? new TcpClient(iPv6!.AddressFamily) : new TcpClient();
            var effectiveTimeout = timeOutMillisecond > 0 ? timeOutMillisecond : 30 * 1000;
            using var linked = cancellationToken.HasValue
                ? CancellationTokenSource.CreateLinkedTokenSource(cancellationToken.Value)
                : new CancellationTokenSource();
            linked.CancelAfter(effectiveTimeout);
            try
            {
                var watch = Stopwatch.StartNew();
#if NETCOREAPP
                await client.ConnectAsync(address, port, linked.Token).ConfigureAwait(false);
#else
                var connectTask = isIPv6 ? client.ConnectAsync(iPv6, port) : client.ConnectAsync(address, port);
                var timeoutTask = Task.Delay(effectiveTimeout, linked.Token);
                var completedTask = await Task.WhenAny(connectTask, timeoutTask).ConfigureAwait(false);
                if (completedTask != connectTask)
                {
                    linked.Cancel();
                    return null;
                }
                await connectTask.ConfigureAwait(false);
#endif

                if (IsAcceptedByLocalProxy(client.Client))
                {
                    var budget = Math.Min(Math.Max(effectiveTimeout - (int)watch.ElapsedMilliseconds, 100), 2000);
                    var answered = await WaitForTargetReplyAsync(client.Client, budget, linked.Token).ConfigureAwait(false);
                    SimpleLogHelper.Debug($"TcpHelper: {address}:{port} was accepted by a local proxy, target answered = {answered}");
                    return answered;
                }

                SimpleLogHelper.Debug($"TcpHelper: Connected to {address}:{port}");
                return true;
            }
            catch (OperationCanceledException)
            {
                SimpleLogHelper.Debug("TcpHelper: Connection cancelled or timed out.");
                return null;
            }
            catch (Exception ex)
            {
                SimpleLogHelper.Debug($"TcpHelper: Error connecting to {address}:{port}: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// try access the address and port, if connect success return true, cancel return null
        /// </summary>
        public static async Task<bool?> TestConnectionAsync(string address, string portStr, CancellationToken? cancellationToken = null, int timeOutMillisecond = 0)
        {
            try
            {
                var port = int.Parse(portStr);
                return await TestConnectionAsync(address, port, cancellationToken, timeOutMillisecond).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                SimpleLogHelper.Debug("TcpHelper: Error connecting to {0}:{1}: {2}", address, portStr, ex.Message);
                return false;
            }
        }
    }
}
